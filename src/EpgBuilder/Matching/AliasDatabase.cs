using System.Text.Json;

namespace EpgBuilder.Matching;

/// <summary>
/// Alternative channel names from the iptv-org database (https://github.com/iptv-org/database),
/// e.g. "NPO 1" ⇄ "Nederland 1". Given a name key and a country, returns all known keys of that channel.
/// </summary>
public sealed class AliasDatabase
{
    private readonly Dictionary<string, List<int>> _byKey = new(StringComparer.Ordinal);
    private readonly List<(string Country, string[] Keys)> _groups = new();

    public static readonly AliasDatabase Empty = new();
    public int Count => _groups.Count;

    public static AliasDatabase Load(string path, ILogger log)
    {
        var db = new AliasDatabase();
        try
        {
            using var fs = File.OpenRead(path);
            using var doc = JsonDocument.Parse(fs);
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                var country = e.TryGetProperty("country", out var c) && c.ValueKind == JsonValueKind.String
                    ? CountryResolver.Canonical(c.GetString()!) : "";
                var keys = new HashSet<string>(StringComparer.Ordinal);
                if (e.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String)
                    AddKey(keys, n.GetString());
                if (e.TryGetProperty("alt_names", out var alts) && alts.ValueKind == JsonValueKind.Array)
                    foreach (var a in alts.EnumerateArray())
                        if (a.ValueKind == JsonValueKind.String) AddKey(keys, a.GetString());
                if (e.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
                {
                    var k = NameNormalizer.FromChannelId(id.GetString()!);
                    if (!k.IsEmpty) keys.Add(k.Compact);
                }
                if (keys.Count < 2) continue; // no alternatives -> nothing to add
                var idx = db._groups.Count;
                db._groups.Add((country, keys.ToArray()));
                foreach (var k in keys)
                {
                    if (!db._byKey.TryGetValue(k, out var list)) db._byKey[k] = list = new List<int>(1);
                    list.Add(idx);
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            log.LogWarning("Alias database could not be read: {Message}", ex.Message);
        }
        return db;

        static void AddKey(HashSet<string> keys, string? name)
        {
            var k = NameNormalizer.Normalize(name, stripPrefix: false);
            if (!k.IsEmpty) keys.Add(k.Compact);
        }
    }

    /// <summary>All alternative keys for <paramref name="compact"/> within the given countries (any country if empty).</summary>
    public IEnumerable<string> Expand(string compact, IReadOnlySet<string> countries)
    {
        if (!_byKey.TryGetValue(compact, out var groups)) yield break;
        foreach (var g in groups)
        {
            var (country, keys) = _groups[g];
            if (countries.Count > 0 && country.Length > 0 && !countries.Contains(country)) continue;
            foreach (var k in keys)
                if (k != compact) yield return k;
        }
    }
}
