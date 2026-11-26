using System.Net;
using System.Text;
using EpgBuilder;
using EpgBuilder.Output;
using EpgBuilder.Sources;
using EpgBuilder.Xtream;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory, // appsettings.json next to the dll, whatever the working dir
});

// Optional user settings next to overrides.json; environment variables still win.
var configDir = builder.Configuration["Epg:ConfigDir"] ?? "/config";
builder.Configuration.AddJsonFile(Path.Combine(Path.GetFullPath(configDir), "settings.json"), optional: true, reloadOnChange: false);
builder.Configuration.AddEnvironmentVariables();

builder.Services.Configure<EpgOptions>(builder.Configuration.GetSection("Epg"));
builder.Services.AddHttpClient("epg", c =>
    {
        c.Timeout = TimeSpan.FromMinutes(20);
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; EpgBuilder/1.0)");
    })
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10),
    });
builder.Services.AddResponseCompression(); // the guide's channel list is ~5 MB of JSON
builder.Services.AddSingleton<XtreamClient>();
builder.Services.AddSingleton<SourceDownloader>();
builder.Services.AddSingleton<BuildPipeline>();
builder.Services.AddSingleton<Worker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<Worker>());

var app = builder.Build();
var opts = app.Services.GetRequiredService<IOptions<EpgOptions>>().Value;
app.Services.GetRequiredService<BuildPipeline>().LoadPreviousStatus();

// `dotnet run -- --once`: build once and exit (handy for testing).
if (args.Contains("--once"))
{
    var pipeline = app.Services.GetRequiredService<BuildPipeline>();
    await pipeline.TryRunAsync(CancellationToken.None);
    return pipeline.Status.Success ? 0 : 1;
}

app.UseResponseCompression();

string Out(string file) => Path.GetFullPath(Path.Combine(opts.OutputDir, file)); // Results.File needs an absolute path
string BaseUrl(HttpRequest r) => $"{r.Scheme}://{r.Host}";

IResult ServeFile(string file, string contentType) =>
    File.Exists(Out(file))
        ? Results.File(Out(file), contentType, enableRangeProcessing: true, lastModified: File.GetLastWriteTimeUtc(Out(file)))
        : Results.Problem("Not built yet, try again in a few minutes.", statusCode: 503);

string[] getHead = ["GET", "HEAD"];
app.MapMethods("/epg.xml.gz", getHead, () => ServeFile("epg.xml.gz", "application/gzip"));
app.MapMethods("/channels.txt", getHead, () => ServeFile("channels.txt", "text/plain; charset=utf-8"));
app.MapMethods("/unmatched.csv", getHead, () => ServeFile("unmatched.csv", "text/csv; charset=utf-8"));
app.MapMethods("/review.csv", getHead, () => ServeFile("review.csv", "text/csv; charset=utf-8"));
app.MapMethods("/excluded.txt", getHead, () => ServeFile("excluded.txt", "text/plain; charset=utf-8"));
app.MapMethods("/status.json", getHead, (BuildPipeline p) => Results.Json(p.Status));

// The playlist contains your stream URLs (with credentials): only expose this service on your LAN.
app.MapMethods("/playlist.m3u", getHead, async (HttpRequest req) =>
{
    if (!File.Exists(Out("playlist.m3u"))) return Results.Problem("Not built yet.", statusCode: 503);
    var text = (await File.ReadAllTextAsync(Out("playlist.m3u"))).Replace(OutputWriter.BaseUrlPlaceholder, BaseUrl(req));
    return Results.Text(text, "audio/x-mpegurl", Encoding.UTF8);
});

app.MapPost("/rebuild", (Worker w, BuildPipeline p) =>
{
    if (p.IsRunning) return Results.Accepted(value: "A build is already running.");
    w.TriggerNow();
    return Results.Accepted(value: "Rebuild started.");
});

// Visual guide: a TV-guide grid of what is in epg.xml.gz.
app.MapGet("/guide", () => Results.Content(GuidePage.Html, "text/html; charset=utf-8"));
app.MapGet("/api/guide/channels", () => ServeFile(GuideIndex.FileName, "application/json; charset=utf-8"));
app.MapGet("/api/guide/programmes", ([FromQuery] string[] keys, long from, long to) =>
{
    if (keys.Length == 0 || keys.Length > 200 || to <= from || to - from > 3 * 86400)
        return Results.BadRequest("Pass 1-200 keys and a window of at most 3 days.");
    return Results.Json(GuideIndex.ReadProgrammes(opts.DatabasePath, keys, from, to));
});

// Player on the /guide page: redirects to the provider's HLS stream, live or catch-up (?start=unix&minutes=n).
// The provider URL contains your credentials, like the playlist: LAN only.
app.MapGet("/play/{id:long}.m3u8", async (long id, long? start, int? minutes, XtreamClient x, CancellationToken ct) =>
{
    if (start is null) return Results.Redirect(x.LiveHlsUrl(id));
    if (minutes is null or < 1 or > 24 * 60 || start > DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        return Results.BadRequest("Catch-up needs a start in the past and 1-1440 minutes.");
    var zone = await x.GetServerTimeZoneAsync(ct);
    return Results.Redirect(x.TimeshiftHlsUrl(id, DateTimeOffset.FromUnixTimeSeconds(start.Value), minutes.Value, zone));
});

app.MapGet("/", (HttpRequest req, BuildPipeline p) => Results.Content(StatusPage.Render(p.Status, BaseUrl(req), p.IsRunning), "text/html; charset=utf-8"));

app.Run();
return 0;
