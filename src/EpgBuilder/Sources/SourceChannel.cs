using EpgBuilder.Matching;

namespace EpgBuilder.Sources;

/// <summary>A &lt;channel&gt; found in a source file, plus programme statistics gathered while scanning.</summary>
public sealed class SourceChannel
{
    public required string Source { get; init; }
    public required int Priority { get; init; }
    public required string FilePath { get; init; }
    public required string FileLabel { get; init; }
    public required string Id { get; init; }

    public List<string> Names { get; } = new();
    public string? Icon { get; set; }
    public string? Country { get; set; }

    public int ProgrammeCount { get; set; }
    public long MinStart { get; set; } = long.MaxValue;
    public long MaxStop { get; set; } = long.MinValue;

    /// <summary>Name keys derived from display-names and the id (used for exact matching).</summary>
    public List<NameKey> Keys { get; } = new();

    /// <summary>
    /// Keys for fuzzy matching: display-names only, because ids like "skysportsf1.uk" lose word boundaries.
    /// Falls back to the id key when the channel has no display-name.
    /// </summary>
    public List<NameKey> FuzzyKeys { get; } = new();

    public string Ref => $"{Source}:{Id}";
    public string DisplayName => Names.FirstOrDefault() ?? Id;

    /// <summary>Hours of programme data after <paramref name="now"/>.</summary>
    public double FutureHours(long now) => ProgrammeCount == 0 ? 0 : Math.Max(0, MaxStop - now) / 3600.0;

    public override string ToString() => $"{Ref} ({DisplayName})";
}
