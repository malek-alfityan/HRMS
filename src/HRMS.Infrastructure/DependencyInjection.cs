using HRMS.Infrastructure.Persistence;
using HRMS.Infrastructure.Persistence.Interceptors;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the database. The host must also register an ICurrentUser implementation
    /// (the Web project does this), because the auditing interceptor needs it.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Hrms")
            ?? throw new InvalidOperationException("Connection string 'Hrms' is missing from configuration.");

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<AuditingSaveChangesInterceptor>();

        services.AddDbContext<HrmsDbContext>((serviceProvider, options) => options
            .UseSqlServer(connectionString)
            .AddInterceptors(serviceProvider.GetRequiredService<AuditingSaveChangesInterceptor>()));

        return services;
    }
}
