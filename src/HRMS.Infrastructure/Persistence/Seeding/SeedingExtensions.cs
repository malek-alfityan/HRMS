using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.Infrastructure.Persistence.Seeding;

public static class SeedingExtensions
{
    /// <summary>Adds the development sample data. Call it only when the environment is Development.</summary>
    public static async Task SeedDevelopmentDataAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        // DbContext and UserManager are scoped services, so they need their own scope outside a web request.
        await using var scope = services.CreateAsyncScope();
        var seeder = ActivatorUtilities.CreateInstance<DevelopmentDataSeeder>(scope.ServiceProvider);
        await seeder.SeedAsync(cancellationToken);
    }

    /// <summary>Applies the migrations that the database does not have yet.</summary>
    public static async Task UpdateDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<HrmsDbContext>().Database.MigrateAsync(cancellationToken);
    }

    public static async Task<SetupState> GetSetupStateAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FirstSetup>().GetStateAsync(cancellationToken);
    }

    /// <summary>Whether a password follows the rules for accounts.</summary>
    public static async Task<bool> IsPasswordAllowedAsync(this IServiceProvider services, string password)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FirstSetup>().IsPasswordAllowedAsync(password);
    }

    /// <summary>Prepares an empty production database. A broken rule throws DomainException, and then nothing is saved.</summary>
    public static async Task RunFirstSetupAsync(
        this IServiceProvider services, FirstSetupInput input, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FirstSetup>().RunAsync(input, cancellationToken);
    }
}
