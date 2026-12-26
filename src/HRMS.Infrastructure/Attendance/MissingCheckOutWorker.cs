using HRMS.Infrastructure.Background;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HRMS.Infrastructure.Attendance;

/// <param name="ScanMinutes">Setting Hrms:MissingCheckOutScanMinutes. 0 turns the search off.</param>
internal sealed record MissingCheckOutSettings(int ScanMinutes);

/// <summary>Looks for forgotten check-outs, so people are notified even when nobody opens an attendance page.</summary>
internal sealed class MissingCheckOutWorker(
    IServiceScopeFactory scopes, MissingCheckOutSettings settings, ILogger<MissingCheckOutWorker> logger)
    : PeriodicWorker(scopes, settings.ScanMinutes, logger)
{
    protected override async Task WorkAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var count = await services.GetRequiredService<MissingCheckOuts>().MarkAllAsync(cancellationToken);

        if (count > 0)
        {
            logger.LogInformation("Marked {Count} attendance sessions as missing their check-out", count);
        }
    }
}
