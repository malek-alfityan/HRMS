using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HRMS.Infrastructure.Attendance;

/// <param name="ScanMinutes">Setting Hrms:MissingCheckOutScanMinutes. 0 turns the search off.</param>
internal sealed record MissingCheckOutSettings(int ScanMinutes);

/// <summary>
/// Looks for forgotten check-outs when the site starts and then every hour, so people are notified even when
/// nobody opens an attendance page.
/// </summary>
internal sealed class MissingCheckOutWorker(
    IServiceScopeFactory scopes, MissingCheckOutSettings settings, ILogger<MissingCheckOutWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (settings.ScanMinutes <= 0)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(settings.ScanMinutes));

        do
        {
            await ScanAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task ScanAsync(CancellationToken cancellationToken)
    {
        try
        {
            // The database context belongs to one piece of work, so every search gets a new one.
            await using var scope = scopes.CreateAsyncScope();
            var count = await scope.ServiceProvider.GetRequiredService<MissingCheckOuts>().MarkAllAsync(cancellationToken);

            if (count > 0)
            {
                logger.LogInformation("Marked {Count} attendance sessions as missing their check-out", count);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // For example the database is down. The site keeps running and the next search tries again.
            logger.LogError(exception, "The search for missing check-outs failed");
        }
    }
}
