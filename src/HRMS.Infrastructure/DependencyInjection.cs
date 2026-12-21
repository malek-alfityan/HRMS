using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Hrms")
            ?? throw new InvalidOperationException("Connection string 'Hrms' is missing from configuration.");

        services.AddDbContext<HrmsDbContext>(options => options.UseSqlServer(connectionString));

        return services;
    }
}
