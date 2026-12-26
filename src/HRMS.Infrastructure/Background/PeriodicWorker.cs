using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HRMS.Infrastructure.Background;

/// <summary>Repeats one piece of work when the site starts and then every few minutes. 0 minutes turns it off.</summary>
internal abstract class PeriodicWorker(IServiceScopeFactory scopes, int minutes, ILogger logger) : BackgroundService
{
    protected abstract Task WorkAsync(IServiceProvider services, CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (minutes <= 0)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutes));

        do
        {
            await TryWorkAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task TryWorkAsync(CancellationToken cancellationToken)
    {
        try
        {
            // The database context belongs to one piece of work, so every round gets a new one.
            await using var scope = scopes.CreateAsyncScope();
            await WorkAsync(scope.ServiceProvider, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // For example the database is down. The site keeps running and the next round tries again.
            logger.LogError(exception, "{Worker} failed", GetType().Name);
        }
    }
}
