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
}
