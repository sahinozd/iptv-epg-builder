using EpgBuilder.Sources;

namespace EpgBuilder.Matching;

/// <summary>
/// Maps logical channels to source channels. Order of precedence:
/// 1. override (overrides.json)  2. provider epg_channel_id equals a source channel id
/// 3. exact normalized name (same country)  4. iptv-org alternative name  5. fuzzy name (same country, digits must agree).
/// Among equally good candidates the one with the most upcoming programme data wins; the others fill gaps.
/// </summary>
public sealed class Matcher
{
    private readonly MatchingOptions _opt;
    private readonly AliasDatabase _aliases;
    private readonly Overrides _overrides;
    private readonly long _now;

    private readonly Dictionary<string, List<SourceChannel>> _byId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<SourceChannel>> _byRef = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<SourceChannel>> _byKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<SourceChannel>> _byToken = new(StringComparer.Ordinal);

    public List<string> Warnings { get; } = new();

    public Matcher(IEnumerable<SourceChannel> channels, AliasDatabase aliases, Overrides overrides, MatchingOptions opt, long now)
    {
        _opt = opt;
        _aliases = aliases;
        _overrides = overrides;
        _now = now;
        foreach (var ch in channels)
        {
            if (ch.ProgrammeCount == 0) continue; // a channel without programmes is useless
            Add(_byId, ch.Id, ch);
            Add(_byRef, ch.Ref, ch);
            foreach (var k in ch.Keys)
            {
                Add(_byKey, k.Compact, ch);
                Add(_byKey, k.AltCompact, ch);
            }
            foreach (var k in ch.FuzzyKeys)
            {
                foreach (var t in k.Tokens)
                    if (IsIndexToken(t)) Add(_byToken, t, ch);
                Add(_byToken, PrefixToken(k.Compact), ch);
            }
        }
    }

    public void Match(LogicalChannel lc)
    {
        // 1. overrides
        string? target = null;
        if (_overrides.Channels.TryGetValue(lc.Key, out var t)) target = t;
        else
            foreach (var s in lc.Streams)
                if (_overrides.Streams.TryGetValue(s.StreamId.ToString(), out t)) { target = t; break; }

        if (target is not null)
        {
            target = target.Trim();
            if (target.Length == 0 || target is "-" || target.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                lc.DisabledByOverride = true;
                return;
            }
            var ch = ResolveTarget(target);
            if (ch is not null)
            {
                lc.Match = new MatchResult { Primary = ch, Method = "override", Score = 100 };
                return;
            }
            Warnings.Add($"Override for '{lc.Key}' points to '{target}', which was not found in any source (or has no programmes).");
        }

        // 2-4. exact matches
        var exact = new Dictionary<SourceChannel, (double Score, string Method)>(ReferenceEqualityComparer.Instance);
        void AddExact(SourceChannel ch, double score, string method)
        {
            if (!exact.TryGetValue(ch, out var e) || e.Score < score) exact[ch] = (score, method);
        }

        foreach (var pid in lc.ProviderIds)
            if (_byId.TryGetValue(pid, out var list))
                foreach (var ch in list) AddExact(ch, 100, "provider-id");

        var keys = new HashSet<string>(StringComparer.Ordinal);
        if (!lc.Name.IsEmpty) { keys.Add(lc.Name.Compact); keys.Add(lc.Name.AltCompact); }
        if (lc.Countries.Count == 0 || lc.Countries.Contains("us") || lc.Countries.Contains("ca"))
            foreach (var cs in CallSigns(lc))
                foreach (var suffix in CallSignSuffixes) keys.Add(cs + suffix);
        // names of the channel the provider id points to are often cleaner than the stream name
        foreach (var ch in exact.Keys.ToList())
            foreach (var k in ch.Keys)
                if (k.Digits == lc.Name.Digits) keys.Add(k.Compact);

        foreach (var k in keys)
            if (_byKey.TryGetValue(k, out var list))
                foreach (var ch in list)
                    if (CountryOk(lc, ch)) AddExact(ch, 95, "name");

        foreach (var k in keys.SelectMany(k => _aliases.Expand(k, lc.Countries)).Distinct().Where(k => !keys.Contains(k)))
            if (_byKey.TryGetValue(k, out var list))
                foreach (var ch in list)
                    if (CountryOk(lc, ch)) AddExact(ch, 93, "alias");

        if (exact.Count > 0)
        {
            lc.Match = Choose(exact);
            return;
        }

        // 5. fuzzy within the same country
        if (lc.Name.IsEmpty) return;
        var threshold = lc.Countries.Count == 0 ? _opt.FuzzyAcceptUnknownCountry : _opt.FuzzyAccept;
        SourceChannel? bestCh = null;
        double bestScore = 0;
        SourceChannel? suggestion = null;
        double suggestionScore = 0;
        foreach (var ch in FuzzyCandidates(lc.Name))
        {
            if (!CountryOk(lc, ch)) continue;
            foreach (var k in ch.FuzzyKeys)
            {
                var score = Score(lc.Name, k);
                if (score <= 0) continue;
                if (score >= threshold && (score > bestScore
                    || (score == bestScore && bestCh is not null && ch.FutureHours(_now) > bestCh.FutureHours(_now))))
                {
                    bestCh = ch;
                    bestScore = score;
                }
                if (score > suggestionScore) { suggestion = ch; suggestionScore = score; }
            }
        }
        if (bestCh is not null)
        {
            lc.Match = new MatchResult { Primary = bestCh, Method = "fuzzy", Score = Math.Round(bestScore, 1) };
            return;
        }

        // 6. same name in another country (foreign channels inside a country list, e.g. "T2: CNN TURK" under NL)
        if (lc.Countries.Count > 0 && lc.Name.Compact.Length >= 5)
        {
            foreach (var k in new[] { lc.Name.Compact, lc.Name.AltCompact }.Distinct())
                if (k.Length >= 5 && _byKey.TryGetValue(k, out var list))
                    foreach (var ch in list) AddExact(ch, 90, "name-other-country");
            if (exact.Count > 0)
            {
                lc.Match = Choose(exact);
                return;
            }
        }

        if (suggestion is not null)
        {
            lc.Suggestion = suggestion;
            lc.SuggestionScore = Math.Round(suggestionScore, 1);
        }
    }

    /// <summary>Best candidate = most upcoming data (in 12h steps), then match quality, then source priority.</summary>
    private MatchResult Choose(Dictionary<SourceChannel, (double Score, string Method)> candidates)
    {
        var ranked = candidates.OrderByDescending(kv => Math.Floor(kv.Key.FutureHours(_now) / 12))
            .ThenByDescending(kv => kv.Value.Score)
            .ThenByDescending(kv => kv.Key.Priority)
            .ThenByDescending(kv => kv.Key.ProgrammeCount)
            .ToList();
        var best = ranked[0];
        var result = new MatchResult { Primary = best.Key, Method = best.Value.Method, Score = best.Value.Score };
        foreach (var (ch, _) in ranked.Skip(1))
        {
            if (result.Fills.Count >= _opt.MaxFillSources) break;
            if (ch.Source == best.Key.Source && ch.Id == best.Key.Id) continue;
            if (result.Fills.Any(f => f.Source == ch.Source && f.Id == ch.Id)) continue;
            result.Fills.Add(ch);
        }
        return result;
    }

    // US/CA station call signs: "US: CW (KSTW)", "TV: A3 NEW YORK 02 WCBS CBS" -> kstw, wcbs
    private static readonly System.Text.RegularExpressions.Regex CallSignRegex = new(
        @"\(([KW][A-Z]{2,3})(?:-(?:DT|TV|LD|CD|D)\d?)?\)|\b([KW][A-Z]{3})(?:-(?:DT|TV|LD|CD|D)\d?)?\s+(?:CBS|NBC|ABC|FOX|CW|PBS|MNT|MYTV|ION|IND|TELEMUNDO|UNIVISION)\b",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly string[] CallSignSuffixes = ["", "dt", "tv", "ld", "cd", "d"];

    private static IEnumerable<string> CallSigns(LogicalChannel lc) =>
        lc.Streams.SelectMany(s => CallSignRegex.Matches(s.Name))
            .Select(m => (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).ToLowerInvariant())
            .Distinct();

    private IEnumerable<SourceChannel> FuzzyCandidates(NameKey name)
    {
        var seen = new HashSet<SourceChannel>(ReferenceEqualityComparer.Instance);
        var lists = name.Tokens.Where(IsIndexToken).Distinct()
            .Select(t => _byToken.TryGetValue(t, out var l) ? l : null)
            .Where(l => l is not null)
            .OrderBy(l => l!.Count)
            .Take(2) // the two rarest words are enough to find a near-identical name
            .ToList();
        if (_byToken.TryGetValue(PrefixToken(name.Compact), out var byPrefix)) lists.Add(byPrefix);

        foreach (var list in lists)
            foreach (var ch in list!)
                if (seen.Add(ch) && ch.FuzzyKeys.Any(k => LengthsClose(k.Compact.Length, name.Compact.Length) || LengthsClose(k.AltCompact.Length, name.AltCompact.Length)))
                    yield return ch;
    }

    private SourceChannel? ResolveTarget(string target)
    {
        if (_byRef.TryGetValue(target, out var list) || _byId.TryGetValue(target, out list))
            return list.OrderByDescending(c => c.FutureHours(_now)).ThenByDescending(c => c.ProgrammeCount).First();
        return null;
    }

    private static bool CountryOk(LogicalChannel lc, SourceChannel ch) =>
        lc.Countries.Count == 0 || ch.Country is null || lc.Countries.Contains(ch.Country);

    /// <summary>Similarity 0-100. Returns 0 if the numbers in the names differ.</summary>
    public static double Score(NameKey a, NameKey b)
    {
        if (a.Digits != b.Digits) return 0;
        if (a.Compact.Length < 3 || b.Compact.Length < 3) return a.Compact == b.Compact ? 100 : 0;
        if (ShortWordChanged(a, b) || ShortWordChanged(b, a)) return 0;
        var r1 = Ratio(a.Compact, b.Compact);
        var r2 = Ratio(a.AltCompact, b.AltCompact);
        var r3 = Ratio(string.Join(' ', a.Tokens.Order(StringComparer.Ordinal)), string.Join(' ', b.Tokens.Order(StringComparer.Ordinal)));
        var score = Math.Max(r1, Math.Max(r2, r3));

        if (IsTruncation(a, b) || IsTruncation(b, a)) score = Math.Max(score, 91);
        return score;
    }

    /// <summary>"E! ENTERTAINM" vs "E! Entertainment": same words, only the last one cut off.</summary>
    private static bool IsTruncation(NameKey shortName, NameKey longName)
    {
        var s = shortName.Tokens;
        var l = longName.Tokens;
        if (s.Length != l.Length || shortName.Compact.Length < 8) return false;
        for (var i = 0; i < s.Length - 1; i++)
            if (s[i] != l[i]) return false;
        var (last, full) = (s[^1], l[^1]);
        return last.Length >= 4 && full.Length > last.Length && full.StartsWith(last, StringComparison.Ordinal)
               && shortName.Compact.Length >= longName.Compact.Length * 0.75;
    }

    /// <summary>A short word (≤3 letters) was changed into a similar but different one: "GEM" vs "GET".</summary>
    private static bool ShortWordChanged(NameKey a, NameKey b)
    {
        foreach (var x in a.Tokens)
        {
            if (x.Length > 3 || x.All(char.IsDigit) || b.Tokens.Contains(x)) continue;
            foreach (var y in b.Tokens)
            {
                if (y.Length > 4 || y.All(char.IsDigit) || x.Contains(y) || y.Contains(x)) continue;
                if (Ratio(x, y) >= 50) return true;
            }
        }
        return false;
    }

    public static double Ratio(string x, string y)
    {
        if (x == y) return 100;
        var max = Math.Max(x.Length, y.Length);
        if (max == 0) return 100;
        return 100.0 * (1 - (double)Levenshtein(x, y) / max);
    }

    public static int Levenshtein(string a, string b)
    {
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) prev[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }

    private static bool LengthsClose(int a, int b) => Math.Abs(a - b) <= Math.Max(2, Math.Max(a, b) * 0.25);
    private static bool IsIndexToken(string t) => t.Length >= 3 && !t.All(char.IsDigit);
    private static string PrefixToken(string compact) => "#" + (compact.Length > 4 ? compact[..4] : compact);

    private static void Add(Dictionary<string, List<SourceChannel>> d, string key, SourceChannel ch)
    {
        if (string.IsNullOrEmpty(key)) return;
        if (!d.TryGetValue(key, out var list)) d[key] = list = new List<SourceChannel>(1);
        if (list.Count == 0 || !ReferenceEquals(list[^1], ch)) list.Add(ch);
    }
}
