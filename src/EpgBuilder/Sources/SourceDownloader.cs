using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using EpgBuilder.Matching;
using EpgBuilder.Xtream;
using Microsoft.Extensions.Options;

namespace EpgBuilder.Sources;

/// <summary>A downloaded XMLTV file belonging to a source.</summary>
public sealed record SourceFile(string Source, int Priority, string Label, string LocalPath, string? CountryHint);

/// <summary>Resolves the configured sources to file URLs and downloads them into the cache (conditional GET).</summary>
public sealed partial class SourceDownloader(
    IHttpClientFactory httpFactory,
    IOptions<EpgOptions> options,
    XtreamClient xtream,
    ILogger<SourceDownloader> log)
{
    private EpgOptions O => options.Value;

    [GeneratedRegex(@"(?:href|src)\s*=\s*[""']([^""']+)[""']|(https?://[^\s""'<>]+)", RegexOptions.IgnoreCase)]
    private static partial Regex LinkRegex();

    public async Task<List<SourceFile>> DownloadAllAsync(List<string> errors, CancellationToken ct)
    {
        var jobs = new List<(SourceOptions Src, string Url, string Label, string? Country)>();
        foreach (var src in O.Sources.Where(s => s.Enabled && !string.IsNullOrWhiteSpace(s.Name)))
        {
            try
            {
                switch (src.Kind.ToLowerInvariant())
                {
                    case "xtream":
                        jobs.Add((src, xtream.XmltvUrl, "xmltv", null));
                        break;
                    case "url":
                        foreach (var u in src.Urls)
                            jobs.Add((src, u, FileLabel(u), CountryHint(src, u)));
                        break;
                    case "index":
                        foreach (var u in await ResolveIndexAsync(src, ct))
                            jobs.Add((src, u, FileLabel(u), CountryHint(src, u)));
                        break;
                    default:
                        errors.Add($"Source {src.Name}: unknown Kind '{src.Kind}'");
                        break;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                errors.Add($"Source {src.Name}: could not list files ({ex.Message})");
                log.LogWarning(ex, "Listing source {Source} failed", src.Name);
                // fall back to whatever is cached for this source
                var dir = Path.Combine(O.CacheDir, Safe(src.Name));
                if (Directory.Exists(dir))
                    foreach (var f in Directory.GetFiles(dir).Where(f => !f.EndsWith(".meta", StringComparison.Ordinal)))
                        jobs.Add((src, "", Path.GetFileName(f), CountryHint(src, f)));
            }
        }

        var result = new List<SourceFile>();
        var gate = new SemaphoreSlim(Math.Max(1, O.DownloadParallelism));
        var tasks = jobs.Select(async job =>
        {
            await gate.WaitAsync(ct);
            try
            {
                var path = job.Url.Length == 0
                    ? Path.Combine(O.CacheDir, Safe(job.Src.Name), Safe(job.Label))
                    : await DownloadAsync(job.Src.Name, job.Url, job.Label, errors, ct);
                if (path is not null && File.Exists(path))
                    lock (result) result.Add(new SourceFile(job.Src.Name, job.Src.Priority, job.Label, path, job.Country));
            }
            finally { gate.Release(); }
        });
        await Task.WhenAll(tasks);
        return result.OrderBy(r => r.Source).ThenBy(r => r.Label).ToList();
    }

    /// <summary>Downloads a single URL into the cache folder of <paramref name="sourceName"/>; returns the local path.</summary>
    public async Task<string?> DownloadAsync(string sourceName, string url, string label, List<string> errors, CancellationToken ct)
    {
        var dir = Path.Combine(O.CacheDir, Safe(sourceName));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, Safe(label));
        var metaPath = path + ".meta";
        var meta = File.Exists(path) && File.Exists(metaPath)
            ? JsonSerializer.Deserialize<CacheMeta>(await File.ReadAllTextAsync(metaPath, ct)) ?? new CacheMeta()
            : new CacheMeta();

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                var http = httpFactory.CreateClient("epg");
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                if (meta.ETag is not null) req.Headers.TryAddWithoutValidation("If-None-Match", meta.ETag);
                if (meta.LastModified is not null) req.Headers.TryAddWithoutValidation("If-Modified-Since", meta.LastModified);
                using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                if (resp.StatusCode == HttpStatusCode.NotModified)
                {
                    log.LogDebug("{Source}/{Label}: not modified", sourceName, label);
                    return path;
                }
                resp.EnsureSuccessStatusCode();
                var tmp = path + ".tmp";
                await using (var fs = File.Create(tmp))
                    await resp.Content.CopyToAsync(fs, ct);
                if (new FileInfo(tmp).Length < 64)
                    throw new InvalidDataException("downloaded file is (almost) empty");
                File.Move(tmp, path, overwrite: true);
                meta = new CacheMeta
                {
                    ETag = resp.Headers.ETag?.ToString(),
                    LastModified = resp.Content.Headers.LastModified?.ToString("R"),
                };
                await File.WriteAllTextAsync(metaPath, JsonSerializer.Serialize(meta), ct);
                log.LogInformation("{Source}/{Label}: downloaded {Size:N0} bytes", sourceName, label, new FileInfo(path).Length);
                return path;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                if (attempt < 3)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5 * attempt), ct);
                    continue;
                }
                var msg = $"{sourceName}/{label}: download failed ({ex.Message})" + (File.Exists(path) ? ", using cached copy" : "");
                lock (errors) errors.Add(msg);
                log.LogWarning("{Message}", msg);
            }
        }
        return File.Exists(path) ? path : null;
    }

    private async Task<List<string>> ResolveIndexAsync(SourceOptions src, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(src.Url)) throw new InvalidOperationException("Url is required for Kind=Index");
        var http = httpFactory.CreateClient("epg");
        var html = await http.GetStringAsync(src.Url, ct);
        var include = new Regex(src.Include ?? @"\.xml(\.gz)?$", RegexOptions.IgnoreCase);
        var exclude = string.IsNullOrWhiteSpace(src.Exclude) ? null : new Regex(src.Exclude, RegexOptions.IgnoreCase);
        var baseUri = new Uri(src.Url);
        var urls = new SortedSet<string>(StringComparer.Ordinal);
        foreach (Match m in LinkRegex().Matches(html))
        {
            var raw = WebUtility.HtmlDecode(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
            if (!Uri.TryCreate(baseUri, raw, out var abs)) continue;
            var u = abs.ToString();
            var file = FileLabel(u);
            if (!include.IsMatch(file)) continue;
            if (exclude is not null && exclude.IsMatch(file)) continue;
            urls.Add(u);
        }
        if (urls.Count == 0) throw new InvalidDataException($"no files matched '{include}' on {src.Url}");
        log.LogInformation("Source {Source}: {Count} files listed", src.Name, urls.Count);
        return urls.ToList();
    }

    private static string FileLabel(string url)
    {
        var path = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.AbsolutePath : url;
        var name = Path.GetFileName(path.TrimEnd('/'));
        return string.IsNullOrEmpty(name) ? "file.xml" : Uri.UnescapeDataString(name);
    }

    private static string? CountryHint(SourceOptions src, string urlOrPath)
    {
        if (string.IsNullOrWhiteSpace(src.CountryHintPattern)) return null;
        var m = Regex.Match(Path.GetFileName(urlOrPath), src.CountryHintPattern, RegexOptions.IgnoreCase);
        return m.Success && m.Groups[1].Value.Length == 2 ? CountryResolver.Canonical(m.Groups[1].Value) : null;
    }

    public static string Safe(string name) =>
        string.Concat(name.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_'));

    private sealed class CacheMeta
    {
        public string? ETag { get; set; }
        public string? LastModified { get; set; }
    }
}
