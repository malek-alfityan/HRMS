using HRMS.Infrastructure.Background;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HRMS.Infrastructure.Employees;

/// <param name="ScanMinutes">Setting Hrms:ContractEndScanMinutes. 0 turns the search off.</param>
internal sealed record ContractEndSettings(int ScanMinutes);

/// <summary>Looks for contracts that end soon, so HR has time to decide.</summary>
internal sealed class ContractEndWorker(
    IServiceScopeFactory scopes, ContractEndSettings settings, ILogger<ContractEndWorker> logger)
    : PeriodicWorker(scopes, settings.ScanMinutes, logger)
{
    protected override async Task WorkAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var count = await services.GetRequiredService<ContractEnds>().NotifyAllAsync(cancellationToken);

        if (count > 0)
        {
            logger.LogInformation("Notified HR of {Count} contracts that end soon", count);
        }
    }
}
