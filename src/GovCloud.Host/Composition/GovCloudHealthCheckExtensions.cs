using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GovCloud.Host;

/// <summary>
/// Liveness is the host process only.
/// Readiness is PostgreSQL (<see cref="HealthCheckTags.Database"/>) and RabbitMQ (<see cref="HealthCheckTags.Queue"/>).
/// Either dependency missing or down keeps <c>/health/ready</c> Unhealthy.
/// </summary>
internal static class GovCloudHealthCheckExtensions
{
    internal const string LivePath = "/health/live";
    internal const string ReadyPath = "/health/ready";

    private static readonly TimeSpan DependencyCheckTimeout = TimeSpan.FromSeconds(5);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static IServiceCollection AddGovCloudHealthChecks(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHealthChecks()
            .AddCheck(
                HealthCheckNames.Process,
                () => HealthCheckResult.Healthy("فرآیند میزبان در حال اجرا است."),
                tags: [HealthCheckTags.Live])
            .AddCheck<PostgresReadinessCheck>(
                HealthCheckNames.Postgres,
                failureStatus: HealthStatus.Unhealthy,
                tags: [HealthCheckTags.Ready, HealthCheckTags.Database],
                timeout: DependencyCheckTimeout)
            .AddCheck<RabbitMqReadinessCheck>(
                HealthCheckNames.RabbitMq,
                failureStatus: HealthStatus.Unhealthy,
                tags: [HealthCheckTags.Ready, HealthCheckTags.Queue],
                timeout: DependencyCheckTimeout);

        return services;
    }

    public static WebApplication MapGovCloudHealthChecks(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapHealthChecks(LivePath, CreateOptions(HealthCheckTags.Live))
            .AllowAnonymous()
            .ExcludeFromDescription();
        app.MapHealthChecks(ReadyPath, CreateOptions(HealthCheckTags.Ready))
            .AllowAnonymous()
            .ExcludeFromDescription();

        return app;
    }

    private static HealthCheckOptions CreateOptions(string tag) =>
        new()
        {
            Predicate = registration => registration.Tags.Contains(tag),
            ResponseWriter = WriteResponseAsync,
        };

    internal static Task WriteResponseAsync(HttpContext httpContext, HealthReport report)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(report);

        // Exception and Data stay off the wire. A database check can put SQL or secrets there.
        var checks = new HealthCheckEntryDocument[report.Entries.Count];
        var index = 0;
        foreach (var (name, entry) in report.Entries)
        {
            checks[index++] = new HealthCheckEntryDocument(
                name,
                entry.Status.ToString(),
                entry.Exception is null ? entry.Description : name switch
                {
                    HealthCheckNames.Postgres => PostgresReadinessCheck.UnavailableDescription,
                    HealthCheckNames.RabbitMq => RabbitMqReadinessCheck.UnavailableDescription,
                    _ => "بررسی آمادگی سرویس موفق نبود.",
                },
                entry.Tags.ToArray());
        }

        var document = new HealthCheckDocument(report.Status.ToString(), checks);
        return httpContext.Response.WriteAsJsonAsync(document, JsonOptions, httpContext.RequestAborted);
    }
}

internal static class HealthCheckTags
{
    internal const string Live = "live";
    internal const string Ready = "ready";

    /// <summary>PostgreSQL readiness check.</summary>
    internal const string Database = "db";

    /// <summary>Queue readiness check.</summary>
    internal const string Queue = "queue";
}

internal static class HealthCheckNames
{
    internal const string Process = "process";
    internal const string Postgres = "postgres";
    internal const string RabbitMq = "rabbitmq";
}

internal sealed record HealthCheckDocument(
    string Status,
    IReadOnlyList<HealthCheckEntryDocument> Checks);

internal sealed record HealthCheckEntryDocument(
    string Name,
    string Status,
    string? Description,
    IReadOnlyList<string> Tags);
