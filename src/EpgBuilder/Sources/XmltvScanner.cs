using System.Xml;
using EpgBuilder.Matching;
using EpgBuilder.Xmltv;

namespace EpgBuilder.Sources;

public static class XmltvScanner
{
    /// <summary>
    /// Pass 1: reads all &lt;channel&gt; elements and counts programmes per channel without keeping programme content.
    /// A broken file is read as far as possible.
    /// </summary>
    public static List<SourceChannel> ScanChannels(SourceFile file, ILogger log)
    {
        var channels = new Dictionary<string, SourceChannel>(StringComparer.Ordinal);
        SourceChannel Get(string id)
        {
            if (!channels.TryGetValue(id, out var ch))
            {
                ch = new SourceChannel
                {
                    Source = file.Source, Priority = file.Priority, FilePath = file.LocalPath,
                    FileLabel = file.Label, Id = id,
                };
                channels[id] = ch;
            }
            return ch;
        }

        try
        {
            using var stream = Xmltv.Xmltv.OpenMaybeGzip(file.LocalPath);
            using var r = Xmltv.Xmltv.CreateReader(stream);
            while (!r.EOF)
            {
                if (r.NodeType != XmlNodeType.Element) { r.Read(); continue; }
                if (r.LocalName == "channel")
                {
                    var id = r.GetAttribute("id");
                    if (string.IsNullOrWhiteSpace(id)) { r.Skip(); continue; }
                    var ch = Get(id.Trim());
                    using (var sub = r.ReadSubtree())
                    {
                        while (sub.Read())
                        {
                            if (sub.NodeType != XmlNodeType.Element) continue;
                            if (sub.LocalName == "display-name")
                            {
                                var name = sub.ReadElementContentAsString().Trim();
                                if (name.Length > 0 && !ch.Names.Contains(name)) ch.Names.Add(name);
                            }
                            else if (sub.LocalName == "icon" && ch.Icon is null)
                            {
                                ch.Icon = sub.GetAttribute("src");
                            }
                        }
                    }
                    r.Skip();
                }
                else if (r.LocalName == "programme")
                {
                    var id = r.GetAttribute("channel");
                    if (!string.IsNullOrWhiteSpace(id)
                        && Xmltv.Xmltv.TryParseTime(r.GetAttribute("start"), out var start))
                    {
                        var ch = Get(id.Trim());
                        ch.ProgrammeCount++;
                        if (start < ch.MinStart) ch.MinStart = start;
                        var stop = Xmltv.Xmltv.TryParseTime(r.GetAttribute("stop"), out var s) && s > start ? s : start + 1800;
                        if (stop > ch.MaxStop) ch.MaxStop = stop;
                    }
                    r.Skip();
                }
                else
                {
                    r.Read();
                }
            }
        }
        catch (Exception ex) when (ex is XmlException or IOException or InvalidDataException)
        {
            log.LogWarning("{Source}/{File}: XML error after {Count} channels, using what was read ({Message})",
                file.Source, file.Label, channels.Count, ex.Message);
        }

        foreach (var ch in channels.Values)
        {
            ch.Country = NameNormalizer.CountryFromChannelId(ch.Id) ?? file.CountryHint;
            var idKey = NameNormalizer.FromChannelId(ch.Id);
            AddKey(ch.Keys, idKey);
            // some sources (e.g. the provider's own xmltv) use "NL: Name" style display-names too
            foreach (var n in ch.Names)
            {
                var k = NameNormalizer.Normalize(n);
                AddKey(ch.Keys, k);
                AddKey(ch.FuzzyKeys, k);
            }
            if (ch.FuzzyKeys.Count == 0) AddKey(ch.FuzzyKeys, idKey);
        }
        return channels.Values.ToList();

        static void AddKey(List<NameKey> keys, NameKey k)
        {
            if (!k.IsEmpty && !keys.Any(x => x.Compact == k.Compact)) keys.Add(k);
        }
    }

    /// <summary>
    /// Pass 2: streams the programmes of the wanted channel ids in one file to <paramref name="sink"/>
    /// as (channel id, start, stop, inner XML).
    /// </summary>
    public static int ReadProgrammes(string path, IReadOnlySet<string> wantedIds, long minStart, long maxStart,
        Action<string, long, long, string> sink, ILogger log)
    {
        var count = 0;
        try
        {
            using var stream = Xmltv.Xmltv.OpenMaybeGzip(path);
            using var r = Xmltv.Xmltv.CreateReader(stream);
            while (!r.EOF)
            {
                if (r.NodeType != XmlNodeType.Element || r.LocalName != "programme") { r.Read(); continue; }
                var id = r.GetAttribute("channel")?.Trim();
                if (id is null || !wantedIds.Contains(id)
                    || !Xmltv.Xmltv.TryParseTime(r.GetAttribute("start"), out var start)
                    || start < minStart || start > maxStart)
                {
                    r.Skip();
                    continue;
                }
                var stop = Xmltv.Xmltv.TryParseTime(r.GetAttribute("stop"), out var s) ? s : 0;
                var body = r.ReadInnerXml(); // advances past the element
                sink(id, start, stop, body);
                count++;
            }
        }
        catch (Exception ex) when (ex is XmlException or IOException or InvalidDataException)
        {
            log.LogWarning("{File}: XML error after {Count} programmes ({Message})", Path.GetFileName(path), count, ex.Message);
        }
        return count;
    }
}
