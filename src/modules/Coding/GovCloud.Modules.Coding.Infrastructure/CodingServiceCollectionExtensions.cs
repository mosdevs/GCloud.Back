using GovCloud.Modules.Coding.Application;
using GovCloud.Modules.Coding.Infrastructure.Persistence;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Coding.Infrastructure;

public static class CodingServiceCollectionExtensions
{
    public static IServiceCollection AddCodingModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton<IValidateOptions<CodingTreeOptions>, CodingTreeOptionsValidator>();
        services.AddOptions<CodingTreeOptions>()
            .Bind(configuration.GetSection(CodingTreeOptions.SectionName))
            .ValidateOnStart();

        services.TryAddSingleton<IClock, SystemClock>();
        services.AddScoped<IWbsLevelService, WbsLevelService>();
        services.AddScoped<IWbsNodeService, WbsNodeService>();
        services.AddScoped<ObsService>();

        var connectionString = configuration.GetConnectionString("Primary");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddScoped<ICodingStore, UnconfiguredCodingStore>();
            services.AddScoped<IObsStore, UnconfiguredObsStore>();
            return services;
        }

        services.AddDbContext<CodingDbContext>(options =>
            options.UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(CodingModuleMigrations).Assembly.GetName().Name)));

        services.AddScoped<ICodingStore, EfCodingStore>();
        services.AddScoped<IObsStore, EfObsStore>();
        return services;
    }
}
