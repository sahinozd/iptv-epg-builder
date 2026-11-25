using System.Text.RegularExpressions;
using EpgBuilder.Xtream;

namespace EpgBuilder.Matching;

/// <summary>Decides which live streams are "real" TV channels (no radio, PPV, event slots, separators).</summary>
public sealed class ChannelFilter
{
    private const RegexOptions Opts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private readonly List<(Regex Regex, string Pattern)> _category;
    private readonly List<(Regex Regex, string Pattern)> _name;
    private readonly Regex? _radio;
    private readonly Regex? _radioKeep;
    private readonly bool _exclude247;
    private static readonly Regex TwentyFourSeven = new(@"24\s*/\s*7", Opts);

    public ChannelFilter(FilterOptions o)
    {
        _category = o.ExcludeCategoryPatterns.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => (new Regex(p, Opts), p)).ToList();
        _name = o.ExcludeNamePatterns.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => (new Regex(p, Opts), p)).ToList();
        if (o.ExcludeRadio)
        {
            _radio = new Regex(o.RadioPattern, Opts);
            _radioKeep = string.IsNullOrWhiteSpace(o.RadioKeepPattern) ? null : new Regex(o.RadioKeepPattern, Opts);
        }
        _exclude247 = o.Exclude247;
    }

    /// <summary>
    /// True for EPG source channels that are PPV/event slots or radio (the provider's own xmltv lists them),
    /// so they are never used as a match for a real channel.
    /// </summary>
    public bool IsExcludedSourceChannel(IEnumerable<string> names)
    {
        foreach (var n in names)
        {
            // only the name rules: category words like EVENT/REPLAY are real channel names ("Sky Sports Main Event")
            foreach (var (r, _) in _name)
                if (r.IsMatch(n)) return true;
            if (_radio is not null && _radio.IsMatch(n) && (_radioKeep is null || !_radioKeep.IsMatch(n))) return true;
        }
        return false;
    }

    /// <summary>Null when the stream is included, otherwise the reason.</summary>
    public string? ExcludeReason(XtreamStream s, string category)
    {
        foreach (var (r, p) in _category)
            if (r.IsMatch(category)) return $"category /{p}/";
        foreach (var (r, p) in _name)
            if (r.IsMatch(s.Name)) return $"name /{p}/";
        if (_radio is not null && (_radio.IsMatch(s.Name) || _radio.IsMatch(category))
            && (_radioKeep is null || !_radioKeep.IsMatch(s.Name)))
            return "radio";
        if (_exclude247 && (TwentyFourSeven.IsMatch(s.Name) || TwentyFourSeven.IsMatch(category)))
            return "24/7";
        return null;
    }
}
