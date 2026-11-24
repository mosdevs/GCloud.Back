using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GovCloud.Modules.Identity.Infrastructure;

public static class IdentityServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString("Primary");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddScoped<ILocalAccountBySubjectQuery, UnconfiguredLocalAccountBySubjectQuery>();
            return services;
        }

        services.AddDbContext<IdentityDbContext>(options =>
            options.UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(IdentityModuleMigrations).Assembly.GetName().Name)));

        services.AddScoped<ILocalAccountBySubjectQuery, LocalAccountBySubjectQuery>();
        return services;
    }
}
