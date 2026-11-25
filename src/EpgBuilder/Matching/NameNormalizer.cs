using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace EpgBuilder.Matching;

/// <summary>A channel name reduced to comparable keys.</summary>
/// <param name="Tokens">Clean lowercase words, e.g. ["sky","sports","action"].</param>
/// <param name="Compact">Tokens concatenated: "skysportsaction". Used for exact matching.</param>
/// <param name="AltCompact">Compact without filler words (tv, channel, …): "rtl4" for "RTL 4 TV".</param>
/// <param name="Digits">All digit runs, e.g. "4". Two names only match when these are equal (Sky Sports 1 ≠ 2, +1 ≠ live).</param>
public sealed record NameKey(string[] Tokens, string Compact, string AltCompact, string Digits)
{
    public static readonly NameKey Empty = new([], "", "", "");
    public string Display => string.Join(' ', Tokens);
    public bool IsEmpty => Compact.Length == 0;
}

public static partial class NameNormalizer
{
    // Quality / technical tags the provider adds to names. Superscript tags (ᴴᴰ ᴿᴬᵂ …) are dropped earlier.
    private static readonly HashSet<string> QualityTokens = new(StringComparer.Ordinal)
    {
        "hd", "fhd", "uhd", "sd", "hq", "lq", "4k", "8k", "hdr", "hevc", "h264", "h265", "x264", "x265",
        "raw", "vip", "backup", "bk", "fps", "60fps", "50fps", "30fps", "25fps",
        "1080p", "1080i", "720p", "2160p", "3840p", "4320p", "dolby", "multi", "audio", "mobil", "mobile",
    };

    // Words that are often present on one side only ("RTL 4" vs "RTL 4 TV").
    private static readonly HashSet<string> FillerTokens = new(StringComparer.Ordinal)
    {
        "tv", "channel", "television", "televizija", "network", "the",
    };

    // A trailing country word is dropped: "Discovery NL" == "Discovery".
    private static readonly HashSet<string> TrailingCountryTokens = new(StringComparer.Ordinal)
    {
        "nl", "be", "de", "at", "ch", "fr", "es", "pt", "it", "uk", "gb", "us", "usa", "ca", "se", "no", "dk", "fi",
        "pl", "cz", "sk", "hu", "ro", "bg", "gr", "tr", "al", "rs", "hr", "ba", "si", "mk", "me", "ru", "il", "ie",
        "mx", "br", "ar", "au", "nz", "in", "ph", "my", "za", "eu", "latam", "latino", "arabia", "arabic",
        "netherlands", "nederland", "holland", "belgium", "belgie", "deutschland", "germany", "france",
        "espana", "spain", "italia", "italy", "sweden", "sverige", "norway", "norge", "denmark", "danmark",
        "finland", "suomi", "polska", "poland", "portugal", "turkiye", "turkey", "uk", "england", "america",
        "canada", "australia", "ireland", "greece", "hellas", "romania", "hungary", "czech", "serbia", "croatia",
    };

    private static readonly Dictionary<string, string> NumberWords = new(StringComparer.Ordinal)
    {
        ["one"] = "1", ["two"] = "2", ["three"] = "3", ["four"] = "4", ["five"] = "5",
        ["six"] = "6", ["seven"] = "7", ["eight"] = "8", ["nine"] = "9", ["ten"] = "10",
        // English only: "Eén" (VRT), "Uno", "Deux" … are real channel names.
    };

    // "(S)", "(D)", "(MOBIL)", "(BACKUP)" … tags inside parentheses
    [GeneratedRegex(@"\((?:[A-Za-z]{1,2}|MOBIL|MOBILE|BACKUP|BK|MULTI|ENG|SUB|DUB)\)", RegexOptions.IgnoreCase)]
    private static partial Regex ParenTagRegex();

    // "NL: ", "T2: ", "PLAY+: ", "UK| ", "CA FR: " … (no lowercase letters, short)
    [GeneratedRegex(@"^\s*([^:|]{1,14})\s*[:|]\s*(?=\S)")]
    private static partial Regex PrefixRegex();

    [GeneratedRegex(@"\d+")]
    private static partial Regex DigitsRegex();

    // camelCase boundaries in ids: "SkySportsAction" -> "Sky Sports Action"
    [GeneratedRegex(@"(?<=\p{Ll})(?=\p{Lu})")]
    private static partial Regex CamelRegex();

    // word-digit boundary, but keep short codes like "F1", "E4" together: "Sport4" -> "Sport 4"
    [GeneratedRegex(@"(?<=\p{L}{3})(?=\d)")]
    private static partial Regex WordDigitRegex();

    /// <summary>Normalize a provider stream name (strips the "NL:" style prefix).</summary>
    public static NameKey Normalize(string? raw, bool stripPrefix = true)
    {
        if (string.IsNullOrWhiteSpace(raw)) return NameKey.Empty;
        var s = raw;
        if (stripPrefix)
        {
            var m = PrefixRegex().Match(s);
            if (m.Success && !m.Groups[1].Value.Any(char.IsLower))
                s = s[m.Length..];
            s = s.TrimStart(':', '|', ' ');
        }
        var key = Build(s);
        if (key.IsEmpty && stripPrefix) key = Build(raw);
        return key;
    }

    /// <summary>Turn an XMLTV channel id like "BBC.One.HD.uk" or "SkySportsAction.uk" into a name key.</summary>
    public static NameKey FromChannelId(string id)
    {
        var s = id;
        var dot = s.LastIndexOf('.');
        if (dot > 0 && s.Length - dot - 1 is >= 2 and <= 3 && s[(dot + 1)..].All(char.IsAsciiLetter))
            s = s[..dot];
        s = s.Replace('.', ' ').Replace('_', ' ').Replace('-', ' ');
        s = WordDigitRegex().Replace(CamelRegex().Replace(s, " "), " ");
        return Build(s);
    }

    /// <summary>Country suffix of an XMLTV id ("bbc1.uk" -> "uk"), or null.</summary>
    public static string? CountryFromChannelId(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        var dot = id.LastIndexOf('.');
        if (dot <= 0) return null;
        var suffix = id[(dot + 1)..].ToLowerInvariant();
        if (suffix.Length != 2 || !suffix.All(char.IsAsciiLetterLower)) return null;
        return CountryResolver.Canonical(suffix);
    }

    /// <summary>Lowercase, drop accents, superscript tags and symbols; return the clean words.</summary>
    public static string[] CleanWords(string s)
    {
        var sb = new StringBuilder(s.Length + 8);
        foreach (var r in s.Normalize(NormalizationForm.FormD).EnumerateRunes())
        {
            switch (Rune.GetUnicodeCategory(r))
            {
                case UnicodeCategory.NonSpacingMark:
                case UnicodeCategory.SpacingCombiningMark:
                case UnicodeCategory.EnclosingMark:
                case UnicodeCategory.ModifierLetter:   // ᴴᴰ ᴿᴬᵂ ⱽᴵᴾ ʰᵉᵛᶜ
                case UnicodeCategory.ModifierSymbol:
                case UnicodeCategory.OtherSymbol:      // ▶ ⚽ ☼
                case UnicodeCategory.OtherNumber:      // ⁶⁰ ³⁸⁴⁰
                case UnicodeCategory.Format:
                case UnicodeCategory.Control:
                case UnicodeCategory.PrivateUse:
                case UnicodeCategory.Surrogate:
                    continue;
            }
            if (r.Value == '&') { sb.Append(" and "); continue; }
            if (r.Value == '+') { sb.Append(" plus "); continue; }
            if (Rune.IsLetterOrDigit(r)) sb.Append(Rune.ToLowerInvariant(r).ToString());
            else sb.Append(' ');
        }
        return sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    private static NameKey Build(string s)
    {
        var words = CleanWords(ParenTagRegex().Replace(s, " "));
        var tokens = new List<string>(words.Length);
        foreach (var w in words)
        {
            if (QualityTokens.Contains(w)) continue;
            tokens.Add(NumberWords.TryGetValue(w, out var n) ? n : w);
        }
        while (tokens.Count > 1 && TrailingCountryTokens.Contains(tokens[^1]))
            tokens.RemoveAt(tokens.Count - 1);

        if (tokens.Count == 0) return NameKey.Empty;
        var compact = string.Concat(tokens);
        var alt = tokens.Count > 1 ? string.Concat(tokens.Where(t => !FillerTokens.Contains(t))) : compact;
        if (alt.Length == 0) alt = compact;
        return new NameKey(tokens.ToArray(), compact, alt, NumberSignature(tokens));
    }

    /// <summary>
    /// The numbers in a name: "Sky Sports 1" -> "1", "Sky Sport F1" -> "f1", "MTV 00s" -> "0".
    /// Short letter+digit words (f1, e4) are kept whole because the letters are part of the identity.
    /// </summary>
    private static string NumberSignature(List<string> tokens)
    {
        var parts = new List<string>();
        foreach (var t in tokens)
        {
            if (!t.Any(char.IsAsciiDigit)) continue;
            if (ShortAlnumRegex().IsMatch(t)) { parts.Add(t); continue; }
            parts.AddRange(DigitsRegex().Matches(t).Select(m => m.Value.TrimStart('0').PadLeft(1, '0')));
        }
        return string.Join(',', parts);
    }

    [GeneratedRegex(@"^[a-z]{1,2}\d+$")]
    private static partial Regex ShortAlnumRegex();
}
