using System.Text.Json;
using Microsoft.Extensions.Options;

namespace EpgBuilder.Xtream;

public sealed class XtreamStream
{
    public long StreamId { get; init; }
    public long Num { get; init; }
    public string Name { get; init; } = "";
    public string? Icon { get; init; }
    public string? EpgChannelId { get; init; }
    public string CategoryId { get; init; } = "";
    public bool TvArchive { get; init; }
    public int TvArchiveDuration { get; init; }
}

/// <summary>Reads only the live TV part of the Xtream Codes player API.</summary>
public sealed class XtreamClient(IHttpClientFactory httpFactory, IOptions<EpgOptions> options)
{
    private XtreamOptions X => options.Value.Xtream;
    private string Base => X.BaseUrl.TrimEnd('/');
    private string Auth => $"username={Uri.EscapeDataString(X.Username)}&password={Uri.EscapeDataString(X.Password)}";

    public string XmltvUrl => $"{Base}/xmltv.php?{Auth}";

    public string StreamUrl(long streamId) =>
        $"{Base}/live/{Uri.EscapeDataString(X.Username)}/{Uri.EscapeDataString(X.Password)}/{streamId}.{X.StreamExtension}";

    /// <summary>Live stream as HLS (.m3u8): what browsers can play. Used by the player on the /guide page.</summary>
    public string LiveHlsUrl(long streamId) =>
        $"{Base}/live/{Uri.EscapeDataString(X.Username)}/{Uri.EscapeDataString(X.Password)}/{streamId}.m3u8";

    /// <summary>Catch-up (timeshift) as HLS. The start time is in the provider's server time zone.</summary>
    public string TimeshiftHlsUrl(long streamId, DateTimeOffset start, int minutes, TimeZoneInfo serverZone) =>
        $"{Base}/timeshift/{Uri.EscapeDataString(X.Username)}/{Uri.EscapeDataString(X.Password)}/{minutes}/" +
        $"{TimeZoneInfo.ConvertTime(start, serverZone):yyyy-MM-dd:HH-mm}/{streamId}.m3u8";

    private TimeZoneInfo? _serverZone;

    /// <summary>The provider's time zone (server_info.timezone), needed for catch-up URLs. Falls back to the local zone (TZ).</summary>
    public async Task<TimeZoneInfo> GetServerTimeZoneAsync(CancellationToken ct)
    {
        if (_serverZone is not null) return _serverZone;
        try
        {
            using var doc = await GetJsonAsync(null, ct);
            var name = doc.RootElement.TryGetProperty("server_info", out var si) ? Str(si, "timezone") : null;
            if (name is not null && TimeZoneInfo.TryFindSystemTimeZoneById(name, out var zone)) return _serverZone = zone;
        }
        catch (Exception) when (!ct.IsCancellationRequested) { }
        return TimeZoneInfo.Local; // not cached: try the provider again next time
    }

    public void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(X.BaseUrl) || string.IsNullOrWhiteSpace(X.Username) || string.IsNullOrWhiteSpace(X.Password))
            throw new InvalidOperationException("Xtream BaseUrl/Username/Password are not configured (XTREAM_URL, XTREAM_USERNAME, XTREAM_PASSWORD).");
    }

    public async Task<Dictionary<string, string>> GetLiveCategoriesAsync(CancellationToken ct)
    {
        using var doc = await GetJsonAsync("get_live_categories", ct);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return result;
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            var id = Str(e, "category_id");
            if (id is not null) result[id] = Str(e, "category_name") ?? "";
        }
        return result;
    }

    public async Task<List<XtreamStream>> GetLiveStreamsAsync(CancellationToken ct)
    {
        using var doc = await GetJsonAsync("get_live_streams", ct);
        var list = new List<XtreamStream>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            var type = Str(e, "stream_type");
            if (type is not null && !type.Equals("live", StringComparison.OrdinalIgnoreCase)) continue;
            list.Add(new XtreamStream
            {
                StreamId = Lng(e, "stream_id"),
                Num = Lng(e, "num"),
                Name = (Str(e, "name") ?? "").Trim(),
                Icon = NullIfEmpty(Str(e, "stream_icon")),
                EpgChannelId = NullIfEmpty(Str(e, "epg_channel_id")?.Trim()),
                CategoryId = Str(e, "category_id") ?? "",
                TvArchive = Lng(e, "tv_archive") == 1,
                TvArchiveDuration = (int)Lng(e, "tv_archive_duration"),
            });
        }
        return list;
    }

    private async Task<JsonDocument> GetJsonAsync(string? action, CancellationToken ct)
    {
        var http = httpFactory.CreateClient("epg");
        var url = $"{Base}/player_api.php?{Auth}" + (action is null ? "" : $"&action={action}");
        using var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        await using var s = await resp.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(s, cancellationToken: ct);
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v)
            ? v.ValueKind switch
            {
                JsonValueKind.String => v.GetString(),
                JsonValueKind.Number => v.GetRawText(),
                _ => null,
            }
            : null;

    private static long Lng(JsonElement e, string name) => long.TryParse(Str(e, name), out var x) ? x : 0;
}
