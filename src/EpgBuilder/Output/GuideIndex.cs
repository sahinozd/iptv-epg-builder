using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;

namespace EpgBuilder.Output;

/// <summary>Channel list for the /guide viewer, written next to epg.xml.gz on every build.</summary>
public sealed record GuideChannel(
    string Id, string Name, string[] Names, string? Icon, string Country, string Key,
    string Source, string SourceChannel, string[] Fills, string Method, double Score, bool Catchup, long From, int Streams,
    GuideStream[] Play);

/// <summary>A playable provider stream of a channel. ArchiveDays &gt; 0 means catch-up is available.</summary>
public sealed record GuideStream(long Id, string Name, int ArchiveDays);

public sealed record GuideIndexFile(DateTimeOffset Generated, long From, long To, long EpgBytes, long Programmes, List<GuideChannel> Channels);

public sealed record GuideProgramme(
    long Start, long Stop, string Title, string? SubTitle, string? Desc, string[] Categories,
    string? Episode, string? Icon, string Source);

public static class GuideIndex
{
    public const string FileName = "guide-channels.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static void Write(string path, IEnumerable<OutputChannel> channels, long from, long fromWithoutCatchup, long to,
        long epgBytes, long programmes)
    {
        var list = channels.Select(c =>
        {
            var m = c.Logical.Match!;
            var catchup = c.Logical.Streams.Any(s => s.TvArchive);
            return new GuideChannel(
                c.Id, c.DisplayNames.FirstOrDefault() ?? c.Id, c.DisplayNames.ToArray(), c.Icon, c.Logical.Label, c.Logical.Key,
                m.Primary.Source, m.Primary.Id, m.Fills.Select(f => $"{f.Source}:{f.Id}").ToArray(), m.Method,
                Math.Round(m.Score, 1), catchup, catchup ? from : fromWithoutCatchup, c.Logical.Streams.Count,
                c.Logical.Streams
                    .OrderBy(s => IsHevc(s.Name)) // most browsers can't play H.265: offer those last
                    .Select(s => new GuideStream(s.StreamId, s.Name, s.TvArchive ? Math.Max(1, s.TvArchiveDuration) : 0))
                    .ToArray());
        }).ToList();
        OutputWriter.WriteText(path, JsonSerializer.Serialize(new GuideIndexFile(DateTimeOffset.UtcNow, from, to, epgBytes, programmes, list), Json));
    }

    internal static bool IsHevc(string name) =>
        name.Contains("HEVC", StringComparison.OrdinalIgnoreCase) || name.Contains("H265", StringComparison.OrdinalIgnoreCase)
        || name.Contains("H.265", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads programmes of the given channel keys from the history database (read-only, safe during a build).</summary>
    public static Dictionary<string, List<GuideProgramme>> ReadProgrammes(string dbPath, IEnumerable<string> keys, long from, long to)
    {
        var result = new Dictionary<string, List<GuideProgramme>>(StringComparer.Ordinal);
        if (!File.Exists(dbPath)) return result;
        using var db = new SqliteConnection($"Data Source={dbPath};Mode=ReadOnly");
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT start, stop, src, body FROM programmes WHERE chan=$c AND stop>$f AND start<$t ORDER BY start";
        var pc = cmd.Parameters.Add("$c", SqliteType.Text);
        cmd.Parameters.AddWithValue("$f", from);
        cmd.Parameters.AddWithValue("$t", to);
        foreach (var key in keys.Distinct(StringComparer.Ordinal))
        {
            pc.Value = key;
            var list = new List<GuideProgramme>();
            long lastStop = long.MinValue;
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                {
                    long start = r.GetInt64(0), stop = r.GetInt64(1);
                    if (start < lastStop) continue; // same rule as the XMLTV writer
                    lastStop = stop;
                    list.Add(Parse(start, stop, r.GetString(2), r.GetString(3)));
                }
            result[key] = list;
        }
        return result;
    }

    private static readonly XmlReaderSettings ReaderSettings = new()
    {
        CheckCharacters = false,
        DtdProcessing = DtdProcessing.Ignore,
        IgnoreComments = true,
    };

    internal static GuideProgramme Parse(long start, long stop, string src, string body)
    {
        XElement el;
        try
        {
            using var xr = XmlReader.Create(new StringReader("<p>" + body + "</p>"), ReaderSettings);
            el = XElement.Load(xr);
        }
        catch (XmlException)
        {
            var text = System.Text.RegularExpressions.Regex.Replace(body, "<[^>]+>", " ").Trim();
            return new GuideProgramme(start, stop, text.Length > 0 ? text : "?", null, null, [], null, null, src);
        }

        string? First(string name) => el.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim() is { Length: > 0 } v ? v : null;

        string? episode = null;
        var eps = el.Elements().Where(e => e.Name.LocalName == "episode-num").ToList();
        var onscreen = eps.FirstOrDefault(e => (string?)e.Attribute("system") == "onscreen");
        if (onscreen is not null) episode = onscreen.Value.Trim();
        else if (eps.FirstOrDefault(e => (string?)e.Attribute("system") == "xmltv_ns") is { } ns)
            episode = FormatXmltvNs(ns.Value);

        var icon = el.Elements().FirstOrDefault(e => e.Name.LocalName == "icon")?.Attribute("src")?.Value;
        var categories = el.Elements().Where(e => e.Name.LocalName == "category")
            .Select(e => e.Value.Trim()).Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        return new GuideProgramme(start, stop, First("title") ?? "?", First("sub-title"), First("desc"),
            categories, episode, icon, src);
    }

    /// <summary>"2.11.0/1" (zero based season.episode.part) → "S3 E12".</summary>
    internal static string? FormatXmltvNs(string value)
    {
        var parts = value.Split('.');
        static int? Num(string s)
        {
            s = s.Split('/')[0].Trim();
            return int.TryParse(s, out var n) ? n + 1 : null;
        }
        var season = parts.Length > 0 ? Num(parts[0]) : null;
        var ep = parts.Length > 1 ? Num(parts[1]) : null;
        var text = string.Join(' ', new[] { season is { } s ? $"S{s}" : null, ep is { } e ? $"E{e}" : null }.Where(x => x is not null));
        return text.Length > 0 ? text : null;
    }
}
