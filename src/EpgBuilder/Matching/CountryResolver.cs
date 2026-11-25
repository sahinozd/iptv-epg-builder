namespace EpgBuilder.Matching;

/// <summary>
/// Derives the country (or set of countries) of a stream from its Xtream category, e.g. "NL| CANAL+ ONLINE SPORT".
/// The provider's prefixes are not all ISO codes (AR = Arabic world + Argentina, MA = Malta, LA = Latin America,
/// SR = Serbia …), so a keyword in the category text wins over the prefix.
/// Country codes are lowercase ISO-3166 alpha-2, except Great Britain which is "uk" (as XMLTV ids use).
/// </summary>
public static class CountryResolver
{
    private static readonly string[] Arab = ["sa", "ae", "eg", "qa", "kw", "lb", "jo", "ma", "dz", "tn", "iq", "sy", "om", "bh", "ly", "sd", "ye", "ps", "ar"];
    private static readonly string[] Latam = ["co", "cr", "ec", "cl", "pe", "uy", "py", "bo", "ve", "gt", "hn", "sv", "ni", "pa", "do", "pr", "cu", "ar", "mx"];
    private static readonly string[] Caribbean = ["ht", "jm", "tt", "bb", "bs", "do", "pr", "cu", "gy", "sr", "lc", "gd"];
    private static readonly string[] Africa = ["ng", "gh", "ke", "za", "so", "et", "cm", "sn", "ci", "cd", "ug", "tz", "zw", "ao", "mz", "cv", "rw", "zm"];
    private static readonly string[] SouthAsia = ["in", "pk", "bd", "lk", "np", "uk", "us", "ca"];
    private static readonly string[] Balkan = ["rs", "hr", "ba", "si", "me", "mk"];

    private static readonly Dictionary<string, string[]> Prefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["UK"] = ["uk"], ["US"] = ["us"], ["CA"] = ["ca"], ["NL"] = ["nl"], ["BE"] = ["be"], ["DE"] = ["de"],
        ["AT"] = ["at"], ["CH"] = ["ch"], ["FR"] = ["fr"], ["ES"] = ["es"], ["PT"] = ["pt"], ["IT"] = ["it"],
        ["SE"] = ["se"], ["NO"] = ["no"], ["DK"] = ["dk"], ["FI"] = ["fi"], ["IS"] = ["is"], ["PL"] = ["pl"],
        ["CZ"] = ["cz", "sk"], ["HU"] = ["hu"], ["RO"] = ["ro"], ["BG"] = ["bg"], ["GR"] = ["gr"], ["CY"] = ["cy", "gr"],
        ["TR"] = ["tr"], ["AL"] = ["al", "xk"], ["SR"] = ["rs"], ["CG"] = ["me"], ["BH"] = ["ba"], ["HR"] = ["hr"],
        ["SI"] = ["si"], ["MK"] = ["mk"], ["EXYU"] = Balkan, ["RU"] = ["ru"], ["IL"] = ["il"], ["IR"] = ["ir"],
        ["KU"] = ["iq", "tr", "ir", "sy"], ["AG"] = ["af"], ["AM"] = ["am"], ["AZ"] = ["az"], ["GE"] = ["ge"],
        ["KZ"] = ["kz"], ["UZ"] = ["uz"], ["LT"] = ["lt"], ["LV"] = ["lv"], ["EE"] = ["ee"], ["MA"] = ["mt"],
        ["IE"] = ["ie"], ["MX"] = ["mx"], ["BR"] = ["br"], ["AR"] = Arab, ["LA"] = Latam, ["AU"] = ["au"],
        ["NZ"] = ["nz"], ["PH"] = ["ph"], ["ID"] = ["id"], ["TH"] = ["th"], ["VI"] = ["vn"], ["TN"] = ["tw"],
        ["HK"] = ["hk"], ["JP"] = ["jp"], ["KR"] = ["kr"], ["SU"] = ["sr"], ["BO"] = ["bo"], ["VE"] = ["ve"],
        ["CR"] = Caribbean, ["AFR"] = Africa, ["ASIA"] = SouthAsia,
    };

    // Keyword in the category text (after the prefix) -> countries. Multi-word keys are matched as phrases.
    private static readonly (string Phrase, string[] Codes)[] Keywords =
    [
        ("argentina", ["ar"]), ("saudi", ["sa"]), ("ksa", ["sa"]), ("jordan", ["jo"]), ("palestine", ["ps"]),
        ("morocco", ["ma"]), ("maroc", ["ma"]), ("egypt", ["eg"]), ("algeria", ["dz"]), ("algerie", ["dz"]),
        ("tunisia", ["tn"]), ("tunisie", ["tn"]), ("iraq", ["iq"]), ("kuwait", ["kw"]), ("qatar", ["qa"]),
        ("emirates", ["ae"]), ("uae", ["ae"]), ("lebanon", ["lb"]), ("syria", ["sy"]), ("oman", ["om"]),
        ("bahrain", ["bh"]), ("libya", ["ly"]), ("sudan", ["sd"]), ("yemen", ["ye"]),
        ("colombia", ["co"]), ("costa rica", ["cr"]), ("ecuador", ["ec"]), ("chile", ["cl"]), ("peru", ["pe"]),
        ("uruguay", ["uy"]), ("paraguay", ["py"]), ("bolivia", ["bo"]), ("venezuela", ["ve"]), ("guatemala", ["gt"]),
        ("honduras", ["hn"]), ("el salvador", ["sv"]), ("nicaragua", ["ni"]), ("panama", ["pa"]),
        ("dominican", ["do"]), ("dominicana", ["do"]), ("puerto rico", ["pr"]), ("cuba", ["cu"]), ("haiti", ["ht"]),
        ("jamaica", ["jm"]), ("trinidad", ["tt"]), ("barbados", ["bb"]), ("suriname", ["sr"]),
        ("malaysia", ["my"]), ("malta", ["mt"]), ("croatia", ["hr"]), ("hrvatska", ["hr"]),
        ("hindi", ["in"]), ("india", ["in"]), ("tamil", ["in", "lk"]), ("telugu", ["in"]), ("punjabi", ["in", "pk"]),
        ("pakistan", ["pk"]), ("urdu", ["pk"]), ("bangla", ["bd"]), ("bangal", ["bd"]), ("bangladesh", ["bd"]),
        ("sri lanka", ["lk"]), ("nepal", ["np"]), ("philipines", ["ph"]), ("philippines", ["ph"]),
        ("indonesia", ["id"]), ("somali", ["so"]), ("somalia", ["so"]), ("nigeria", ["ng"]), ("ghana", ["gh"]),
        ("kenya", ["ke"]), ("south africa", ["za"]), ("cabo verde", ["cv"]), ("ethiopia", ["et"]),
        ("cameroon", ["cm"]), ("senegal", ["sn"]), ("congo", ["cd", "cg"]), ("uganda", ["ug"]), ("tanzania", ["tz"]),
        ("zimbabwe", ["zw"]), ("angola", ["ao"]), ("mozambique", ["mz"]), ("cyprus", ["cy"]),
        ("afghanistan", ["af"]), ("armenia", ["am"]), ("azerbaijan", ["az"]), ("georgia", ["ge"]),
        ("kazachstan", ["kz"]), ("kazakhstan", ["kz"]), ("uzbekistan", ["uz"]), ("lithuania", ["lt"]),
        ("latvia", ["lv"]), ("vietnam", ["vn"]), ("taiwan", ["tw"]), ("thailand", ["th"]), ("japan", ["jp"]),
        ("korea", ["kr"]), ("hongkong", ["hk"]), ("hong kong", ["hk"]), ("china", ["cn"]),
        ("uk", ["uk"]), ("usa", ["us"]), ("cricket", ["uk", "in", "au"]),
    ];

    public static string Canonical(string code) => code.ToLowerInvariant() switch
    {
        "gb" => "uk",
        var c => c,
    };

    /// <summary>Returns a short label for keys/ids (a country code or the provider prefix) and the set of countries.</summary>
    public static (string Label, HashSet<string> Countries) Resolve(string? categoryName)
    {
        var cat = categoryName ?? "";
        var bar = cat.IndexOf('|');
        var prefix = (bar >= 0 ? cat[..bar] : "").Trim();
        var body = bar >= 0 ? cat[(bar + 1)..] : cat;
        var bodyText = " " + string.Join(' ', NameNormalizer.CleanWords(body)) + " ";

        var countries = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (phrase, codes) in Keywords)
            if (bodyText.Contains(" " + phrase + " ", StringComparison.Ordinal))
                countries.UnionWith(codes);

        if (countries.Count == 0 && Prefixes.TryGetValue(prefix, out var fromPrefix))
            countries.UnionWith(fromPrefix);

        var label = countries.Count == 1
            ? countries.First()
            : prefix.Length > 0 ? new string(prefix.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()) : "xx";
        if (label.Length == 0) label = "xx";
        return (label, countries);
    }
}
