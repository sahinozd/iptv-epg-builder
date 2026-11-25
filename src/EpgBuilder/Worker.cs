using Microsoft.Extensions.Options;

namespace EpgBuilder;

/// <summary>Runs the build on startup and then every <c>RefreshHours</c>. A manual rebuild can be triggered via /rebuild.</summary>
public sealed class Worker(BuildPipeline pipeline, IOptions<EpgOptions> options, ILogger<Worker> log) : BackgroundService
{
    private readonly SemaphoreSlim _trigger = new(0, 1);

    public void TriggerNow()
    {
        if (_trigger.CurrentCount == 0) _trigger.Release();
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var interval = TimeSpan.FromHours(Math.Max(0.25, options.Value.RefreshHours));
        log.LogInformation("Refresh interval: {Interval}", interval);
        var runNow = options.Value.RunOnStartup;
        while (!ct.IsCancellationRequested)
        {
            if (runNow)
            {
                try { await pipeline.TryRunAsync(ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                catch (Exception ex) { log.LogError(ex, "Unexpected error in build"); }
            }
            pipeline.Status.NextRunUtc = DateTimeOffset.UtcNow + interval;
            try
            {
                runNow = true;
                await _trigger.WaitAsync(interval, ct);
            }
            catch (OperationCanceledException) { return; }
        }
    }
}
