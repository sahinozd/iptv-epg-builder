using System.Text.Json;

namespace EpgBuilder.Matching;

/// <summary>
/// Manual mappings from /config/overrides.json. They always win over automatic matching.
/// Target format: "source:channelId" (e.g. "epgshare01:Sky.Sports.Action.HD.uk"), "channelId" (any source),
/// or "none" to force a channel to have no EPG.
/// </summary>
public sealed class Overrides
{
    /// <summary>Logical channel key (column "key" in channels.txt / unmatched.csv) -> target.</summary>
    public Dictionary<string, string> Channels { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Provider stream_id -> target. Applied to the whole logical channel of that stream.</summary>
    public Dictionary<string, string> Streams { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static Overrides Load(string path, ILogger log)
    {
        if (!File.Exists(path)) return new Overrides();
        try
        {
            var o = JsonSerializer.Deserialize<Overrides>(File.ReadAllText(path), new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            }) ?? new Overrides();
            // re-create with case-insensitive comparers
            return new Overrides
            {
                Channels = new Dictionary<string, string>(o.Channels.Where(kv => !kv.Key.StartsWith('_')), StringComparer.OrdinalIgnoreCase),
                Streams = new Dictionary<string, string>(o.Streams.Where(kv => !kv.Key.StartsWith('_')), StringComparer.OrdinalIgnoreCase),
            };
        }
        catch (JsonException ex)
        {
            log.LogError("overrides.json is invalid and is ignored: {Message}", ex.Message);
            return new Overrides();
        }
    }
}
