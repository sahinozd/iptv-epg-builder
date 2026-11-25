namespace EpgBuilder;

/// <summary>Root configuration, bound from the "Epg" section (appsettings.json, /config/settings.json, env vars Epg__*).</summary>
public sealed class EpgOptions
{
    public XtreamOptions Xtream { get; set; } = new();

    /// <summary>Cache, database and generated output live here.</summary>
    public string DataDir { get; set; } = "/data";

    /// <summary>Folder with overrides.json and the optional settings.json.</summary>
    public string ConfigDir { get; set; } = "/config";

    public double RefreshHours { get; set; } = 12;
    public bool RunOnStartup { get; set; } = true;

    /// <summary>How many days of history to keep and publish.</summary>
    public int PastDays { get; set; } = 7;

    /// <summary>
    /// History published for channels without catch-up (tv_archive). Old listings are only playable on catch-up
    /// channels, so a lower value here keeps epg.xml.gz much smaller. Null/empty = same as PastDays.
    /// The database always keeps PastDays for every channel, so this can be changed at any time.
    /// </summary>
    public int? PastDaysWithoutCatchup { get; set; }

    /// <summary>How many days ahead to publish (limited by what the sources offer).</summary>
    public int FutureDays { get; set; } = 7;

    public int DownloadParallelism { get; set; } = 3;

    /// <summary>iptv-org channel database, used for alternative channel names. Empty disables it.</summary>
    public string? AliasDatabaseUrl { get; set; }

    public FilterOptions Filter { get; set; } = new();
    public OutputOptions Output { get; set; } = new();
    public MatchingOptions Matching { get; set; } = new();
    public List<SourceOptions> Sources { get; set; } = new();

    public string CacheDir => Path.Combine(DataDir, "cache");
    public string OutputDir => Path.Combine(DataDir, "output");
    public string DatabasePath => Path.Combine(DataDir, "epg.db");
}

public sealed class XtreamOptions
{
    public string BaseUrl { get; set; } = "";
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";

    /// <summary>Container used in the generated M3U stream URLs (ts or m3u8).</summary>
    public string StreamExtension { get; set; } = "ts";
}

public sealed class FilterOptions
{
    /// <summary>Regexes (case-insensitive) on the category name; a hit excludes the stream.</summary>
    public List<string> ExcludeCategoryPatterns { get; set; } = new();

    /// <summary>Regexes (case-insensitive) on the stream name; a hit excludes the stream.</summary>
    public List<string> ExcludeNamePatterns { get; set; } = new();

    public bool ExcludeRadio { get; set; } = true;

    /// <summary>A stream name matching this is radio…</summary>
    public string RadioPattern { get; set; } = @"\bRADIO\b";

    /// <summary>…unless it also matches this (e.g. "ICI RADIO-CANADA TÉLÉ").</summary>
    public string RadioKeepPattern { get; set; } = @"\b(TV|TELE|TÉLÉ|TELEVISION|TELEVISIÓN)\b";

    /// <summary>Exclude "24/7" loop channels. They almost never have EPG.</summary>
    public bool Exclude247 { get; set; } = false;
}

/// <summary>What goes into epg.xml.gz. Only affects the file; the database keeps everything.</summary>
public sealed class OutputOptions
{
    /// <summary>
    /// Comma separated countries (e.g. "nl,be,uk,de,us") whose channels get EPG. Empty = all countries.
    /// Channels whose country is unknown (4K/8K/mixed categories) are always kept.
    /// </summary>
    public string IncludeCountries { get; set; } = "";

    /// <summary>Programme images (posters). TiviMate shows them in the programme details; ~11% of the file.</summary>
    public bool ProgrammeIcons { get; set; } = true;

    /// <summary>Programme elements left out of the file because TiviMate doesn't show them.</summary>
    public List<string> StripElements { get; set; } = new();

    public HashSet<string> IncludeCountrySet() =>
        IncludeCountries.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(c => Matching.CountryResolver.Canonical(c.ToLowerInvariant()))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
}

public sealed class MatchingOptions
{
    /// <summary>Minimum fuzzy score (0-100) to accept a match when the country is known.</summary>
    public double FuzzyAccept { get; set; } = 90;

    /// <summary>Minimum fuzzy score when the channel's country is unknown (4K/8K/mixed categories).</summary>
    public double FuzzyAcceptUnknownCountry { get; set; } = 94;

    /// <summary>Fuzzy matches below this score are listed in review.csv.</summary>
    public double FuzzyReview { get; set; } = 96;

    /// <summary>Extra sources (besides the best one) used to fill gaps, e.g. the past day.</summary>
    public int MaxFillSources { get; set; } = 2;
}

public sealed class SourceOptions
{
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;

    /// <summary>Xtream (provider xmltv.php), Url (fixed list of URLs) or Index (scrape a page for links).</summary>
    public string Kind { get; set; } = "Url";

    /// <summary>Index page URL (Kind=Index).</summary>
    public string? Url { get; set; }

    /// <summary>Fixed file URLs (Kind=Url).</summary>
    public List<string> Urls { get; set; } = new();

    /// <summary>Regex a link must match (Kind=Index).</summary>
    public string? Include { get; set; }

    /// <summary>Regex that drops a link (Kind=Index).</summary>
    public string? Exclude { get; set; }

    /// <summary>Regex on the file name whose group 1 is a 2-letter country code.</summary>
    public string? CountryHintPattern { get; set; }

    /// <summary>Tie-breaker when two sources cover a channel equally well. Higher wins.</summary>
    public int Priority { get; set; } = 50;
}
