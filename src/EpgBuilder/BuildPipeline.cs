using System.Diagnostics;
using System.Text.Json;
using EpgBuilder.Matching;
using EpgBuilder.Output;
using EpgBuilder.Sources;
using EpgBuilder.Storage;
using EpgBuilder.Xtream;
using Microsoft.Extensions.Options;

namespace EpgBuilder;

public sealed class RunStatus
{
    public DateTimeOffset? StartedUtc { get; set; }
    public DateTimeOffset? FinishedUtc { get; set; }
    public double DurationSeconds { get; set; }
    public bool Success { get; set; }
    public bool Running { get; set; }
    public DateTimeOffset? NextRunUtc { get; set; }
    public int LiveStreams { get; set; }
    public int ExcludedStreams { get; set; }
    public int IncludedStreams { get; set; }
    public int LogicalChannels { get; set; }
    public int MatchedChannels { get; set; }
    public int UnmatchedChannels { get; set; }
    public int MatchedStreams { get; set; }
    public Dictionary<string, int> MatchMethods { get; set; } = new();
    public Dictionary<string, int> PrimarySources { get; set; } = new();
    public int SourceFiles { get; set; }
    public int SourceChannels { get; set; }
    public int OutputChannels { get; set; }
    public long OutputProgrammes { get; set; }
    public long EpgFileBytes { get; set; }
    public string? EpgFrom { get; set; }
    public string? EpgTo { get; set; }
    public List<string> Errors { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
}

/// <summary>One full rebuild: provider channels → sources → matching → history store → output files.</summary>
public sealed class BuildPipeline(
    XtreamClient xtream,
    SourceDownloader downloader,
    IOptions<EpgOptions> options,
    ILogger<BuildPipeline> log)
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private EpgOptions O => options.Value;

    public RunStatus Status { get; private set; } = new();
    public bool IsRunning => _lock.CurrentCount == 0;

    /// <summary>Shows the result of the last build after a container restart.</summary>
    public void LoadPreviousStatus()
    {
        var path = Path.Combine(O.OutputDir, "status.json");
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<RunStatus>(File.ReadAllText(path)) is { } previous)
            {
                previous.Running = false;
                previous.NextRunUtc = null;
                Status = previous;
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            log.LogWarning("Could not read previous status: {Message}", ex.Message);
        }
    }

    public async Task<bool> TryRunAsync(CancellationToken ct)
    {
        if (!await _lock.WaitAsync(0, ct)) return false;
        try
        {
            await RunAsync(ct);
            return true;
        }
        finally { _lock.Release(); }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var st = new RunStatus { StartedUtc = DateTimeOffset.UtcNow, Running = true, NextRunUtc = Status.NextRunUtc };
        Status = st;
        Directory.CreateDirectory(O.OutputDir);
        Directory.CreateDirectory(O.CacheDir);
        try
        {
            await BuildAsync(st, ct);
            st.Success = true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            st.Errors.Add("Cancelled");
            throw;
        }
        catch (Exception ex)
        {
            st.Errors.Add("Build failed: " + ex.Message);
            log.LogError(ex, "Build failed");
        }
        finally
        {
            st.Running = false;
            st.FinishedUtc = DateTimeOffset.UtcNow;
            st.DurationSeconds = Math.Round(sw.Elapsed.TotalSeconds, 1);
            try
            {
                OutputWriter.WriteText(Path.Combine(O.OutputDir, "status.json"),
                    JsonSerializer.Serialize(st, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (IOException ex) { log.LogWarning("Could not write status.json: {Message}", ex.Message); }
            log.LogInformation("Build finished in {Seconds:N0}s, success={Success}", st.DurationSeconds, st.Success);
        }
    }

    private async Task BuildAsync(RunStatus st, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var from = now - (long)O.PastDays * 86400;
        var to = now + (long)O.FutureDays * 86400;

        // 1. provider live channels
        xtream.EnsureConfigured();
        log.LogInformation("Fetching live categories and streams from the provider");
        var categories = await xtream.GetLiveCategoriesAsync(ct);
        var streams = await xtream.GetLiveStreamsAsync(ct);
        st.LiveStreams = streams.Count;
        if (streams.Count == 0) throw new InvalidOperationException("The provider returned no live streams.");

        // 2. filter
        var filter = new ChannelFilter(O.Filter);
        var included = new List<XtreamStream>();
        var excluded = new List<(XtreamStream, string, string)>();
        foreach (var s in streams)
        {
            var cat = categories.GetValueOrDefault(s.CategoryId, "");
            var reason = filter.ExcludeReason(s, cat);
            if (reason is null) included.Add(s);
            else excluded.Add((s, cat, reason));
        }
        st.IncludedStreams = included.Count;
        st.ExcludedStreams = excluded.Count;
        log.LogInformation("{Included:N0} streams included, {Excluded:N0} excluded", included.Count, excluded.Count);

        // 3. group into logical channels
        var logicals = new Dictionary<string, LogicalChannel>(StringComparer.Ordinal);
        foreach (var s in included)
        {
            var cat = categories.GetValueOrDefault(s.CategoryId, "");
            var (label, countries) = CountryResolver.Resolve(cat);
            if (countries.Count == 0 && NameNormalizer.CountryFromChannelId(s.EpgChannelId) is { } idCountry)
            {
                countries.Add(idCountry);
                label = idCountry;
            }
            var name = NameNormalizer.Normalize(s.Name);
            var key = $"{label}|{(name.IsEmpty ? "id" + s.StreamId : name.Compact)}";
            if (!logicals.TryGetValue(key, out var lc))
                logicals[key] = lc = new LogicalChannel { Key = key, Label = label, Name = name, Countries = countries };
            lc.Streams.Add(s);
            lc.Categories.Add(s.CategoryId);
            if (s.EpgChannelId is not null) lc.ProviderIds.Add(s.EpgChannelId);
        }
        st.LogicalChannels = logicals.Count;
        log.LogInformation("{Count:N0} logical channels", logicals.Count);

        // 4. download sources
        var files = await downloader.DownloadAllAsync(st.Errors, ct);
        st.SourceFiles = files.Count;
        var aliases = AliasDatabase.Empty;
        if (!string.IsNullOrWhiteSpace(O.AliasDatabaseUrl))
        {
            var aliasPath = await downloader.DownloadAsync("iptv-org", O.AliasDatabaseUrl, "channels.json", st.Errors, ct);
            if (aliasPath is not null) aliases = AliasDatabase.Load(aliasPath, log);
            log.LogInformation("Alias database: {Count:N0} channels with alternative names", aliases.Count);
        }
        if (files.Count == 0) throw new InvalidOperationException("No EPG source could be downloaded.");

        // 5. pass 1: scan channels
        var sourceChannels = new List<SourceChannel>();
        await Parallel.ForEachAsync(files, new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = ct }, (f, _) =>
        {
            var list = XmltvScanner.ScanChannels(f, log);
            lock (sourceChannels) sourceChannels.AddRange(list);
            log.LogInformation("Scanned {Source}/{File}: {Channels} channels", f.Source, f.Label, list.Count);
            return ValueTask.CompletedTask;
        });
        var slotChannels = sourceChannels.RemoveAll(c => filter.IsExcludedSourceChannel(c.Names));
        log.LogInformation("Ignored {Count:N0} source channels that are PPV/event/radio slots", slotChannels);
        st.SourceChannels = sourceChannels.Count(c => c.ProgrammeCount > 0);

        // 6. match
        var overrides = Overrides.Load(Path.Combine(O.ConfigDir, "overrides.json"), log);
        var matcher = new Matcher(sourceChannels, aliases, overrides, O.Matching, now);
        foreach (var lc in logicals.Values) matcher.Match(lc);
        st.Warnings.AddRange(matcher.Warnings);
        var matched = logicals.Values.Where(l => l.Match is not null).ToList();
        st.MatchedChannels = matched.Count;
        st.UnmatchedChannels = logicals.Values.Count(l => l.Match is null && !l.DisabledByOverride);
        st.MatchedStreams = matched.Sum(l => l.Streams.Count);
        st.MatchMethods = matched.GroupBy(l => l.Match!.Method).ToDictionary(g => g.Key, g => g.Count());
        st.PrimarySources = matched.GroupBy(l => l.Match!.Primary.Source).ToDictionary(g => g.Key, g => g.Count());
        log.LogInformation("Matched {Matched:N0} of {Total:N0} logical channels", matched.Count, logicals.Count);

        // 7. pass 2: read programmes of the chosen source channels into the store
        var wanted = new Dictionary<string, Dictionary<string, List<(string Chan, int Rank)>>>(StringComparer.Ordinal); // file -> id -> targets
        foreach (var lc in matched)
        {
            var m = lc.Match!;
            AddWanted(m.Primary, lc.Key, 0);
            for (var i = 0; i < m.Fills.Count; i++) AddWanted(m.Fills[i], lc.Key, i + 1);
        }

        using (var store = new ProgrammeStore(O.DatabasePath))
        {
            long read = 0;
            using (var writer = store.BeginIncoming())
            {
                foreach (var (file, ids) in wanted)
                {
                    ct.ThrowIfCancellationRequested();
                    var src = files.First(f => f.LocalPath == file).Source;
                    var idSet = ids.Keys.ToHashSet(StringComparer.Ordinal);
                    read += XmltvScanner.ReadProgrammes(file, idSet, from, to, (id, start, stop, body) =>
                    {
                        foreach (var (chan, rank) in ids[id])
                            writer.Add(chan, rank, start, stop, src, body);
                    }, log);
                }
            }
            log.LogInformation("Read {Count:N0} programmes from {Files} files", read, wanted.Count);
            var (mergedChannels, mergedProgrammes) = store.MergeIncoming();
            log.LogInformation("Merged {Programmes:N0} programmes for {Channels:N0} channels", mergedProgrammes, mergedChannels);
            // keep history of channels that still exist, even if they are temporarily unmatched
            var purged = store.Purge(from - 3600, logicals.Keys.ToHashSet(StringComparer.Ordinal));
            log.LogInformation("Purged {Count:N0} old programmes", purged);

            // 8. output channels / ids
            var (outChannels, tvgIds) = BuildOutputChannels(logicals.Values, st);
            var countries = O.Output.IncludeCountrySet();
            if (countries.Count > 0)
            {
                // unknown country (4K/8K/mixed categories) is always kept
                var before = outChannels.Count;
                outChannels = outChannels.Where(c => c.Logical.Countries.Count == 0 || c.Logical.Countries.Overlaps(countries)).ToList();
                log.LogInformation("Countries {Countries}: {Kept:N0} of {Total:N0} channels in epg.xml.gz",
                    string.Join(",", countries.Order()), outChannels.Count, before);
            }
            st.OutputChannels = outChannels.Count;
            var strip = O.Output.StripElements.ToHashSet(StringComparer.Ordinal);
            if (!O.Output.ProgrammeIcons) strip.Add("icon");

            var epgPath = Path.Combine(O.OutputDir, "epg.xml.gz");
            var fromWithoutCatchup = now - (long)(O.PastDaysWithoutCatchup ?? O.PastDays) * 86400;
            st.OutputProgrammes = OutputWriter.WriteXmltv(epgPath, outChannels, store, from, Math.Max(from, fromWithoutCatchup), to, strip);
            st.EpgFileBytes = new FileInfo(epgPath).Length;
            GuideIndex.Write(Path.Combine(O.OutputDir, GuideIndex.FileName), outChannels, from, Math.Max(from, fromWithoutCatchup), to,
                st.EpgFileBytes, st.OutputProgrammes);
            st.EpgFrom = DateTimeOffset.FromUnixTimeSeconds(from).ToString("u");
            st.EpgTo = DateTimeOffset.FromUnixTimeSeconds(to).ToString("u");
            log.LogInformation("Wrote epg.xml.gz: {Channels:N0} channels, {Programmes:N0} programmes, {Size:N0} bytes",
                outChannels.Count, st.OutputProgrammes, st.EpgFileBytes);

            var orderedStreams = included.OrderBy(s => s.Num).ThenBy(s => s.StreamId)
                .Select(s => (s, categories.GetValueOrDefault(s.CategoryId, ""), tvgIds.GetValueOrDefault(s.StreamId)));
            OutputWriter.WriteM3u(Path.Combine(O.OutputDir, "playlist.m3u"), orderedStreams, xtream);
            OutputWriter.WriteChannelsTxt(Path.Combine(O.OutputDir, "channels.txt"), logicals.Values, tvgIds, categories, now);
            OutputWriter.WriteUnmatchedCsv(Path.Combine(O.OutputDir, "unmatched.csv"), logicals.Values, categories);
            OutputWriter.WriteReviewCsv(Path.Combine(O.OutputDir, "review.csv"), logicals.Values, O.Matching.FuzzyReview);
            OutputWriter.WriteExcluded(Path.Combine(O.OutputDir, "excluded.txt"), excluded);
        }

        void AddWanted(SourceChannel ch, string chan, int rank)
        {
            if (!wanted.TryGetValue(ch.FilePath, out var ids)) wanted[ch.FilePath] = ids = new(StringComparer.Ordinal);
            if (!ids.TryGetValue(ch.Id, out var targets)) ids[ch.Id] = targets = new();
            if (!targets.Contains((chan, rank))) targets.Add((chan, rank));
        }
    }

    /// <summary>
    /// Decides the XMLTV channel ids. A stream that has an epg_channel_id from the provider keeps it, so TiviMate
    /// with an Xtream login links it automatically. Streams without one get a generated id, and their exact stream
    /// names are added as display-names so name based matching works too. The M3U uses the same ids as tvg-id.
    /// </summary>
    private static (List<OutputChannel> Channels, Dictionary<long, string> TvgIds) BuildOutputChannels(
        IEnumerable<LogicalChannel> logicals, RunStatus st)
    {
        var all = logicals.ToList();
        var providerIds = all.SelectMany(l => l.ProviderIds).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var usedIds = new HashSet<string>(providerIds, StringComparer.OrdinalIgnoreCase);
        var byId = new Dictionary<string, OutputChannel>(StringComparer.OrdinalIgnoreCase);
        var order = new List<OutputChannel>();
        var tvgIds = new Dictionary<long, string>();
        var conflicts = 0;

        foreach (var lc in all.OrderBy(l => l.Key, StringComparer.Ordinal))
        {
            foreach (var s in lc.Streams)
            {
                string? id = s.EpgChannelId;
                if (id is null)
                {
                    if (lc.Match is null) continue;
                    lc.GeneratedId ??= GenerateId(lc, usedIds);
                    id = lc.GeneratedId;
                }
                tvgIds[s.StreamId] = id;
                if (lc.Match is null) continue;

                if (!byId.TryGetValue(id, out var oc))
                {
                    oc = new OutputChannel(id, lc) { Icon = s.Icon ?? lc.Match.Primary.Icon };
                    byId[id] = oc;
                    order.Add(oc);
                }
                else if (!ReferenceEquals(oc.Logical, lc) && !ReferenceEquals(oc.Logical.Match!.Primary, lc.Match.Primary))
                {
                    // e.g. provider gave "bbc1.uk" to both "UK: BBC ONE" and a different channel: first one wins
                    conflicts++;
                }
                oc.AddName(s.Name);
            }
        }
        foreach (var oc in order)
            oc.AddName(TitleCase(oc.Logical.Name.Display));
        if (conflicts > 0)
            st.Warnings.Add($"{conflicts} streams carry a provider epg_channel_id that our matching links to a different source channel; " +
                            "the EPG of the first one is used for that id (use the M3U playlist for exact per-stream ids).");
        return (order, tvgIds);
    }

    private static string GenerateId(LogicalChannel lc, HashSet<string> used)
    {
        var baseId = string.Concat(lc.Name.Tokens.Select(t => char.ToUpperInvariant(t[0]) + t[1..]));
        if (baseId.Length == 0) baseId = "Channel" + lc.Streams[0].StreamId;
        var suffix = lc.Label.Length is >= 2 and <= 4 ? lc.Label : "xx";
        var id = $"{baseId}.{suffix}";
        for (var n = 2; !used.Add(id); n++) id = $"{baseId}{n}.{suffix}";
        return id;
    }

    private static string TitleCase(string s) =>
        string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
}
