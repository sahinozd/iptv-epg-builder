using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using EpgBuilder.Matching;
using EpgBuilder.Storage;
using EpgBuilder.Xtream;

namespace EpgBuilder.Output;

public static class OutputWriter
{
    /// <summary>Placeholder replaced by http://host:port when the playlist is served.</summary>
    public const string BaseUrlPlaceholder = "{{BASE_URL}}";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Writes the XMLTV file (gzip) atomically. Returns the number of programmes written.</summary>
    public static long WriteXmltv(string path, IReadOnlyCollection<OutputChannel> channels, ProgrammeStore store,
        long from, long fromWithoutCatchup, long to, IReadOnlySet<string> strip)
    {
        var tmp = path + ".tmp";
        long programmes = 0;
        using (var fs = File.Create(tmp))
        using (var gz = new GZipStream(fs, CompressionLevel.Optimal))
        using (var w = XmlWriter.Create(gz, new XmlWriterSettings { Encoding = Utf8, Indent = false, CheckCharacters = false }))
        {
            w.WriteStartDocument();
            w.WriteStartElement("tv");
            w.WriteAttributeString("generator-info-name", "EpgBuilder");
            w.WriteAttributeString("date", DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + " +0000");
            w.WriteWhitespace("\n");

            foreach (var ch in channels)
            {
                w.WriteStartElement("channel");
                w.WriteAttributeString("id", ch.Id);
                foreach (var n in ch.DisplayNames)
                    w.WriteElementString("display-name", n);
                if (!string.IsNullOrWhiteSpace(ch.Icon))
                {
                    w.WriteStartElement("icon");
                    w.WriteAttributeString("src", ch.Icon);
                    w.WriteEndElement();
                }
                w.WriteEndElement();
                w.WriteWhitespace("\n");
            }

            foreach (var ch in channels)
            {
                var chFrom = ch.Logical.Streams.Any(s => s.TvArchive) ? from : fromWithoutCatchup;
                foreach (var p in store.Read(ch.Logical.Key, chFrom, to))
                {
                    w.WriteStartElement("programme");
                    w.WriteAttributeString("start", Xmltv.Xmltv.FormatTime(p.Start));
                    w.WriteAttributeString("stop", Xmltv.Xmltv.FormatTime(p.Stop));
                    w.WriteAttributeString("channel", ch.Id);
                    if (strip.Count == 0) w.WriteRaw(p.Body);
                    else WriteBody(w, p.Body, strip);
                    w.WriteEndElement();
                    w.WriteWhitespace("\n");
                    programmes++;
                }
            }

            w.WriteEndElement();
            w.WriteEndDocument();
        }
        File.Move(tmp, path, overwrite: true);
        return programmes;
    }

    private static readonly XmlReaderSettings FragmentSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        CheckCharacters = false,
        DtdProcessing = DtdProcessing.Ignore,
        IgnoreComments = true,
        IgnoreWhitespace = true,
    };

    /// <summary>Copies the programme's child elements, leaving out the ones in <paramref name="strip"/>.</summary>
    internal static void WriteBody(XmlWriter w, string body, IReadOnlySet<string> strip)
    {
        try
        {
            // parse first so a broken body can't leave the writer half way through an element
            var kept = new StringBuilder(body.Length);
            using (var sw = new StringWriter(kept))
            using (var xw = XmlWriter.Create(sw, new XmlWriterSettings { ConformanceLevel = ConformanceLevel.Fragment, CheckCharacters = false }))
            using (var r = XmlReader.Create(new StringReader(body), FragmentSettings))
            {
                r.Read();
                while (!r.EOF)
                {
                    if (r.NodeType == XmlNodeType.Element && strip.Contains(r.LocalName)) r.Skip();
                    else if (r.NodeType == XmlNodeType.Element) xw.WriteNode(r, defattr: true); // advances past it
                    else r.Read();
                }
            }
            w.WriteRaw(kept.ToString());
        }
        catch (XmlException)
        {
            w.WriteRaw(body); // keep it as it was
        }
    }

    /// <summary>M3U playlist with tvg-id values that match the generated EPG.</summary>
    public static void WriteM3u(string path, IEnumerable<(XtreamStream Stream, string Category, string? TvgId)> streams, XtreamClient xtream)
    {
        var sb = new StringBuilder();
        sb.Append($"#EXTM3U url-tvg=\"{BaseUrlPlaceholder}/epg.xml.gz\" x-tvg-url=\"{BaseUrlPlaceholder}/epg.xml.gz\"\n");
        foreach (var (s, category, tvgId) in streams)
        {
            sb.Append("#EXTINF:-1");
            sb.Append($" tvg-id=\"{Attr(tvgId)}\" tvg-name=\"{Attr(s.Name)}\"");
            if (!string.IsNullOrWhiteSpace(s.Icon)) sb.Append($" tvg-logo=\"{Attr(s.Icon)}\"");
            sb.Append($" group-title=\"{Attr(category)}\"");
            if (s.TvArchive && s.TvArchiveDuration > 0)
                sb.Append($" catchup=\"xc\" catchup-days=\"{s.TvArchiveDuration}\"");
            sb.Append(',').Append(s.Name.Replace('\n', ' ')).Append('\n');
            sb.Append(xtream.StreamUrl(s.StreamId)).Append('\n');
        }
        WriteText(path, sb.ToString());
    }

    /// <summary>One line per included provider stream (tab-separated).</summary>
    public static void WriteChannelsTxt(string path, IEnumerable<LogicalChannel> logicals, IReadOnlyDictionary<long, string> tvgIds,
        IReadOnlyDictionary<string, string> categories, long now)
    {
        var sb = new StringBuilder();
        sb.Append("stream_id\tname\tcategory\tcountry\ttvg_id\tstatus\tmethod\tscore\tsource\tsource_channel\tsource_name\tdays_ahead\tkey\n");
        foreach (var lc in logicals.OrderBy(l => l.Label, StringComparer.Ordinal).ThenBy(l => l.Name.Display, StringComparer.Ordinal))
        {
            var m = lc.Match;
            var status = m is not null ? "ok" : lc.DisabledByOverride ? "disabled" : "no-epg";
            foreach (var s in lc.Streams)
            {
                sb.Append(s.StreamId).Append('\t')
                  .Append(Tsv(s.Name)).Append('\t')
                  .Append(Tsv(categories.GetValueOrDefault(s.CategoryId, ""))).Append('\t')
                  .Append(string.Join(',', lc.Countries.Order())).Append('\t')
                  .Append(Tsv(tvgIds.GetValueOrDefault(s.StreamId, ""))).Append('\t')
                  .Append(status).Append('\t')
                  .Append(m?.Method ?? "").Append('\t')
                  .Append(m is null ? "" : m.Score.ToString("0.#", CultureInfo.InvariantCulture)).Append('\t')
                  .Append(m?.Primary.Source ?? "").Append('\t')
                  .Append(Tsv(m?.Primary.Id ?? "")).Append('\t')
                  .Append(Tsv(m?.Primary.DisplayName ?? "")).Append('\t')
                  .Append(m is null ? "" : (m.Primary.FutureHours(now) / 24).ToString("0.0", CultureInfo.InvariantCulture)).Append('\t')
                  .Append(Tsv(lc.Key)).Append('\n');
            }
        }
        WriteText(path, sb.ToString());
    }

    /// <summary>Channels without EPG, one line per logical channel, with the closest candidate found.</summary>
    public static void WriteUnmatchedCsv(string path, IEnumerable<LogicalChannel> logicals, IReadOnlyDictionary<string, string> categories)
    {
        var sb = new StringBuilder();
        sb.Append("key,country,name,streams,example_stream,categories,closest_candidate,closest_name,closest_score\n");
        foreach (var lc in logicals.Where(l => l.Match is null && !l.DisabledByOverride)
                     .OrderBy(l => l.Label, StringComparer.Ordinal).ThenBy(l => l.Name.Display, StringComparer.Ordinal))
        {
            sb.AppendJoin(',',
                Csv(lc.Key), Csv(string.Join(' ', lc.Countries.Order())), Csv(lc.Name.Display), lc.Streams.Count.ToString(CultureInfo.InvariantCulture),
                Csv(lc.ExampleName), Csv(string.Join(" ; ", lc.Categories.Select(c => categories.GetValueOrDefault(c, c)))),
                Csv(lc.Suggestion?.Ref ?? ""), Csv(lc.Suggestion?.DisplayName ?? ""),
                lc.Suggestion is null ? "" : lc.SuggestionScore.ToString("0.#", CultureInfo.InvariantCulture));
            sb.Append('\n');
        }
        WriteText(path, sb.ToString());
    }

    /// <summary>Less certain matches (fuzzy, alternative name, other country) that are worth a human check.</summary>
    public static void WriteReviewCsv(string path, IEnumerable<LogicalChannel> logicals, double reviewBelow)
    {
        var sb = new StringBuilder();
        sb.Append("key,name,example_stream,method,matched_to,matched_name,score\n");
        foreach (var lc in logicals.Where(l => l.Match is { } m
                         && ((m.Method == "fuzzy" && m.Score < reviewBelow) || m.Method is "alias" or "name-other-country"))
                     .OrderBy(l => l.Match!.Method).ThenBy(l => l.Match!.Score).ThenBy(l => l.Key, StringComparer.Ordinal))
        {
            var m = lc.Match!;
            sb.AppendJoin(',', Csv(lc.Key), Csv(lc.Name.Display), Csv(lc.ExampleName), m.Method, Csv(m.Primary.Ref),
                Csv(string.Join(" / ", m.Primary.Names.Take(3))), m.Score.ToString("0.#", CultureInfo.InvariantCulture));
            sb.Append('\n');
        }
        WriteText(path, sb.ToString());
    }

    public static void WriteExcluded(string path, IEnumerable<(XtreamStream Stream, string Category, string Reason)> excluded)
    {
        var sb = new StringBuilder();
        var list = excluded.ToList();
        sb.Append("# Streams left out of the EPG (radio, PPV, events, separators, …)\n# Summary by reason:\n");
        foreach (var g in list.GroupBy(e => e.Reason).OrderByDescending(g => g.Count()))
            sb.Append($"#   {g.Count(),6}  {g.Key}\n");
        sb.Append("stream_id\tname\tcategory\treason\n");
        foreach (var (s, cat, reason) in list)
            sb.Append(s.StreamId).Append('\t').Append(Tsv(s.Name)).Append('\t').Append(Tsv(cat)).Append('\t').Append(reason).Append('\n');
        WriteText(path, sb.ToString());
    }

    public static void WriteText(string path, string content)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, content, Utf8);
        File.Move(tmp, path, overwrite: true);
    }

    private static string Attr(string? s) => (s ?? "").Replace('"', '\'').Replace('\n', ' ').Replace('\r', ' ');
    private static string Tsv(string s) => s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
    private static string Csv(string s) =>
        s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"").Replace('\n', ' ').Replace('\r', ' ') + "\"" : s;
}
