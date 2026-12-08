using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Analytics;

/// <summary>
/// 每 <see cref="AnalyticsOptions.FlushSeconds"/> 秒把内存缓冲落库一次，停机时再补一次。
/// 写失败的条目会放回缓冲，不会静默丢计数。
/// </summary>
internal sealed class AnalyticsFlushService(
    AnalyticsBuffer buffer,
    IServiceScopeFactory scopeFactory,
    AnalyticsOptions options,
    ILogger<AnalyticsFlushService> logger) : BackgroundService
{
    private static readonly TimeSpan ShutdownFlushTimeout = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Clamp(options.FlushSeconds, 1, 3600));
        using var timer = new PeriodicTimer(interval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await FlushAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // 正常停机；StopAsync 里还会再 flush 一次。
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);

        using var timeout = new CancellationTokenSource(ShutdownFlushTimeout);
        await FlushAsync(timeout.Token);
    }

    private async Task FlushAsync(CancellationToken cancellationToken)
    {
        var entries = buffer.Drain();
        if (entries.Count == 0)
        {
            return;
        }

        IReadOnlyList<AnalyticsEntry> failed;
        try
        {
            using var scope = scopeFactory.CreateScope();
            var analytics = scope.ServiceProvider.GetRequiredService<AnalyticsService>();
            failed = await analytics.WriteAsync(entries, options.RetentionDays, cancellationToken);
        }
        catch (Exception ex)
        {
            buffer.Restore(entries);
            logger.LogWarning(ex, "访问分析 flush 失败，{Count} 条计数已放回缓冲", entries.Count);
            return;
        }

        if (failed.Count > 0)
        {
            buffer.Restore(failed);
            logger.LogWarning(
                "访问分析 flush 有 {Failed}/{Total} 条写入失败，已放回缓冲等待下次重试",
                failed.Count,
                entries.Count);
        }
    }
}
