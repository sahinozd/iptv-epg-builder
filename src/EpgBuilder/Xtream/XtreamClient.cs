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

    private async Task<JsonDocument> GetJsonAsync(string action, CancellationToken ct)
    {
        var http = httpFactory.CreateClient("epg");
        using var resp = await http.GetAsync($"{Base}/player_api.php?{Auth}&action={action}", HttpCompletionOption.ResponseHeadersRead, ct);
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
