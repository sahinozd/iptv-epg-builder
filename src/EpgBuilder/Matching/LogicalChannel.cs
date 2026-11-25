using EpgBuilder.Sources;
using EpgBuilder.Xtream;

namespace EpgBuilder.Matching;

/// <summary>
/// One real-world channel as seen in the provider list: all quality variants
/// ("UK: SKY SPORTS ACTION ᴴᴰ", "UK: SKY SPORTS ACTION ᵁᴸᵀᴿᴬ ᴿᴬᵂ", …) of the same name within the same country group.
/// </summary>
public sealed class LogicalChannel
{
    /// <summary>Stable key, e.g. "uk|skysportsaction". Used in overrides.json, reports and the history database.</summary>
    public required string Key { get; init; }
    public required string Label { get; init; }
    public required NameKey Name { get; init; }
    public required HashSet<string> Countries { get; init; }

    public List<XtreamStream> Streams { get; } = new();
    public HashSet<string> Categories { get; } = new(StringComparer.Ordinal);
    public HashSet<string> ProviderIds { get; } = new(StringComparer.OrdinalIgnoreCase);

    public MatchResult? Match { get; set; }
    public bool DisabledByOverride { get; set; }

    /// <summary>Best rejected candidate, shown in unmatched.csv to make writing an override easy.</summary>
    public SourceChannel? Suggestion { get; set; }
    public double SuggestionScore { get; set; }

    /// <summary>XMLTV id used for streams without a provider epg_channel_id.</summary>
    public string? GeneratedId { get; set; }

    public string ExampleName => Streams.Count > 0 ? Streams[0].Name : Name.Display;
}

public sealed class MatchResult
{
    public required SourceChannel Primary { get; init; }
    public List<SourceChannel> Fills { get; } = new();
    public required string Method { get; init; }
    public required double Score { get; init; }
}
