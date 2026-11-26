using System.Net;
using System.Text;

namespace EpgBuilder;

public static class StatusPage
{
    public static string Render(RunStatus s, string baseUrl, bool running)
    {
        static string E(object? o) => WebUtility.HtmlEncode(o?.ToString() ?? "");
        static string T(DateTimeOffset? t) => t?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "–";
        var sb = new StringBuilder();
        sb.Append("""
            <!doctype html><html lang="en"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>EPG Builder</title>
            <style>
            :root{--bg:#f6f7f9;--card:#fff;--fg:#1d2330;--muted:#667085;--line:#e4e7ec;--ok:#12805c;--bad:#c4320a;--accent:#3056d3}
            @media (prefers-color-scheme:dark){:root{--bg:#12151b;--card:#1b2028;--fg:#e6e9ef;--muted:#98a2b3;--line:#2c333f;--ok:#3ccf91;--bad:#ff7a59;--accent:#7b9bff}}
            body{margin:0;background:var(--bg);color:var(--fg);font:15px/1.5 system-ui,sans-serif}
            main{max-width:900px;margin:0 auto;padding:24px 16px}
            h1{font-size:22px;margin:0 0 4px} h2{font-size:16px;margin:24px 0 8px}
            .muted{color:var(--muted)} .card{background:var(--card);border:1px solid var(--line);border-radius:10px;padding:16px;margin-top:12px}
            .grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(160px,1fr));gap:12px}
            .num{font-size:24px;font-weight:600;font-variant-numeric:tabular-nums} .ok{color:var(--ok)} .bad{color:var(--bad)}
            code{background:var(--bg);padding:2px 6px;border-radius:6px;word-break:break-all}
            table{border-collapse:collapse;width:100%} td{padding:6px 4px;border-top:1px solid var(--line);vertical-align:top}
            a{color:var(--accent)} button{font:inherit;padding:6px 14px;border-radius:8px;border:1px solid var(--line);background:var(--card);color:var(--fg);cursor:pointer}
            ul{margin:4px 0;padding-left:20px}
            .ver{font-size:13px;font-weight:400;color:var(--muted);font-variant-numeric:tabular-nums}
            </style></head><body><main>
            """);
        sb.Append($"<h1>EPG Builder <span class=ver>{E(AppVersion.Display)}</span></h1>");
        var state = running ? "<span class=muted>building…</span>"
            : s.FinishedUtc is null ? "<span class=muted>no build yet</span>"
            : s.Success ? "<span class=ok>last build OK</span>" : "<span class=bad>last build failed</span>";
        sb.Append($"<div class=muted>{state} · finished {T(s.FinishedUtc)} · {s.DurationSeconds:N0}s · next run {T(s.NextRunUtc)}</div>");

        sb.Append("<div class=card><table>");
        void Row(string label, string path, string note) =>
            sb.Append($"<tr><td>{label}</td><td><a href=\"{path}\"><code>{E(baseUrl + path)}</code></a><div class=muted>{note}</div></td></tr>");
        Row("EPG for TiviMate", "/epg.xml.gz", "Use as EPG source (Xtream login or M3U).");
        Row("View the guide", "/guide", "Browse the contents of epg.xml.gz as a TV guide.");
        Row("M3U playlist", "/playlist.m3u", "Optional: provider channels with matching tvg-id. Contains your credentials, keep it on your LAN.");
        Row("All channels", "/channels.txt", "Every included stream with its EPG id, source and match method.");
        Row("Not matched", "/unmatched.csv", "Channels without EPG, with the closest candidate.");
        Row("Check these", "/review.csv", "Fuzzy matches with a lower score.");
        Row("Excluded", "/excluded.txt", "Radio, PPV, events and separators that were left out.");
        sb.Append("</table></div>");

        sb.Append("<div class=card><div class=grid>");
        void Stat(string label, object value) => sb.Append($"<div><div class=num>{E(value)}</div><div class=muted>{label}</div></div>");
        Stat("live streams", s.LiveStreams.ToString("N0"));
        Stat("included streams", s.IncludedStreams.ToString("N0"));
        Stat("channels (variants merged)", s.LogicalChannels.ToString("N0"));
        var pct = s.LogicalChannels == 0 ? 0 : 100.0 * s.MatchedChannels / s.LogicalChannels;
        Stat($"channels with EPG ({pct:0}%)", s.MatchedChannels.ToString("N0"));
        Stat("streams with EPG", s.MatchedStreams.ToString("N0"));
        Stat("programmes", s.OutputProgrammes.ToString("N0"));
        Stat("epg.xml.gz", $"{s.EpgFileBytes / 1048576.0:0.0} MB");
        Stat("source files", s.SourceFiles.ToString("N0"));
        sb.Append("</div></div>");

        if (s.MatchMethods.Count > 0 || s.PrimarySources.Count > 0)
        {
            sb.Append("<div class=card><div class=grid><div><b>Match method</b><ul>");
            foreach (var kv in s.MatchMethods.OrderByDescending(k => k.Value)) sb.Append($"<li>{E(kv.Key)}: {kv.Value:N0}</li>");
            sb.Append("</ul></div><div><b>Main source</b><ul>");
            foreach (var kv in s.PrimarySources.OrderByDescending(k => k.Value)) sb.Append($"<li>{E(kv.Key)}: {kv.Value:N0}</li>");
            sb.Append("</ul></div></div></div>");
        }
        if (s.Errors.Count > 0 || s.Warnings.Count > 0)
        {
            sb.Append("<h2>Messages</h2><div class=card><ul>");
            foreach (var e in s.Errors) sb.Append($"<li class=bad>{E(e)}</li>");
            foreach (var w in s.Warnings.Take(50)) sb.Append($"<li>{E(w)}</li>");
            sb.Append("</ul></div>");
        }
        sb.Append("""<div class=card><form method=post action="/rebuild"><button>Rebuild now</button></form></div>""");
        sb.Append("</main></body></html>");
        return sb.ToString();
    }
}
