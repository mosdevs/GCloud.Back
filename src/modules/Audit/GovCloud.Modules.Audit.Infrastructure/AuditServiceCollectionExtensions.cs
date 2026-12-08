using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.Modules.Audit.Infrastructure.Siem;
using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Audit.Infrastructure;

public static class AuditServiceCollectionExtensions
{
    public static IServiceCollection AddAuditModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton<IValidateOptions<SiemExportOptions>, SiemExportOptionsValidator>();
        services.AddOptions<SiemExportOptions>()
            .Bind(configuration.GetSection(SiemExportOptions.SectionName))
            .ValidateOnStart();

        services.TryAddSingleton<IClock, SystemClock>();
        var connectionString = configuration.GetConnectionString("Primary");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddSingleton<IAuditEventStore, UnconfiguredAuditEventStore>();
            services.AddSingleton<IAuditLogReader, UnconfiguredAuditLogReader>();
        }
        else
        {
            services.AddSingleton<IAuditEventStore>(_ => new NpgsqlAuditEventStore(connectionString));
            services.AddSingleton<IAuditLogReader>(_ => new NpgsqlAuditLogReader(connectionString));
            services.AddSingleton<ISiemExportQueue>(_ => new NpgsqlSiemExportQueue(connectionString));
            services.AddSingleton<ISiemExportSink>(serviceProvider =>
            {
                var options = serviceProvider.GetRequiredService<IOptions<SiemExportOptions>>().Value;
                if (!options.Siem)
                {
                    // Integrations:Siem is false. This drain does not write a file and does not
                    // contact an employer SIEM. Stage 26 owns that endpoint (SEC-05).
                    return new NoOpSiemExportSink();
                }

                return new FileSiemExportSink(options.SiemFile.Directory!);
            });
            services.AddHostedService<SiemExportProcessor>();
        }

        services.AddSingleton<IAuditEventWriter, AuditEventWriter>();
        services.AddSingleton<IAuditOutcomeRecorder, AuditOutcomeRecorder>();
        return services;
    }
}
