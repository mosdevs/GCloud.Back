using GovCloud.SharedKernel.Time;
using MassTransit;
using Microsoft.Extensions.Options;

namespace GovCloud.Host;

internal static class GovCloudMessagingExtensions
{
    public static IServiceCollection AddGovCloudMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<RequestTrace>();
        services.Configure<OutboxOptions>(configuration.GetSection(OutboxOptions.SectionName));

        var rabbitMq = configuration.GetConnectionString(ReadinessConnectionStringNames.RabbitMq);
        var enabled = configuration.GetValue($"{OutboxOptions.SectionName}:Enabled", false);
        if (!enabled || !TryGetAmqpUri(rabbitMq, out var endpoint))
        {
            return services;
        }

        services.AddMassTransit(bus =>
        {
            bus.SetKebabCaseEndpointNameFormatter();
            bus.AddConsumer<ContractEndedConsumer>();
            bus.UsingRabbitMq((context, configurator) =>
            {
                configurator.Host(endpoint);
                configurator.ConfigureEndpoints(context);
            });
        });

        services.AddHostedService<OutboxPublisher>();
        return services;
    }

    public static WebApplication UseGovCloudRequestTrace(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseMiddleware<RequestTraceMiddleware>();
        return app;
    }

    internal static bool TryGetAmqpUri(string? connectionString, out Uri endpoint)
    {
        endpoint = null!;
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return false;
        }

        return Uri.TryCreate(connectionString, UriKind.Absolute, out endpoint!)
            && (endpoint.Scheme == "amqp" || endpoint.Scheme == "amqps");
    }
}
