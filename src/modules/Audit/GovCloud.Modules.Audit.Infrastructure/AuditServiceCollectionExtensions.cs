using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GovCloud.Modules.Audit.Infrastructure;

public static class AuditServiceCollectionExtensions
{
    public static IServiceCollection AddAuditModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddSingleton<IClock, SystemClock>();
        var connectionString = configuration.GetConnectionString("Primary");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddSingleton<IAuditEventStore, UnconfiguredAuditEventStore>();
        }
        else
        {
            services.AddSingleton<IAuditEventStore>(_ => new NpgsqlAuditEventStore(connectionString));
        }

        services.AddSingleton<IAuditEventWriter, AuditEventWriter>();
        services.AddSingleton<IAuditOutcomeRecorder, AuditOutcomeRecorder>();
        return services;
    }
}
