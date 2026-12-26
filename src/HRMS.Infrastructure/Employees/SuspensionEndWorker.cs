using HRMS.Infrastructure.Background;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HRMS.Infrastructure.Employees;

/// <param name="ScanMinutes">Setting Hrms:SuspensionEndScanMinutes. 0 turns the search off.</param>
internal sealed record SuspensionEndSettings(int ScanMinutes);

/// <summary>Brings employees back when the planned time of their suspension is over.</summary>
internal sealed class SuspensionEndWorker(
    IServiceScopeFactory scopes, SuspensionEndSettings settings, ILogger<SuspensionEndWorker> logger)
    : PeriodicWorker(scopes, settings.ScanMinutes, logger)
{
    protected override async Task WorkAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var count = await services.GetRequiredService<SuspensionEnds>().ReturnAllAsync(cancellationToken);

        if (count > 0)
        {
            logger.LogInformation("Brought {Count} employees back from their suspension", count);
        }
    }
}
