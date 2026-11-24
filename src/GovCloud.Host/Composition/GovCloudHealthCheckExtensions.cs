using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GovCloud.Host;

/// <summary>
/// Liveness and readiness for the host process.
/// Stage 1 does not connect to PostgreSQL or the queue. <see cref="HealthCheckTags.Database"/>
/// and <see cref="HealthCheckTags.Queue"/> are reserved for stage 2. Remove
/// <see cref="HealthCheckNames.Dependencies"/> when those checks are registered;
/// the aggregate status is the worst result, so the placeholder does not hide a later failure.
/// </summary>
internal static class GovCloudHealthCheckExtensions
{
    internal const string LivePath = "/health/live";
    internal const string ReadyPath = "/health/ready";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static IServiceCollection AddGovCloudHealthChecks(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHealthChecks()
            .AddCheck(
                HealthCheckNames.Process,
                () => HealthCheckResult.Healthy("فرآیند میزبان در حال اجرا است."),
                tags: [HealthCheckTags.Live])
            .AddCheck(
                HealthCheckNames.Dependencies,
                () => HealthCheckResult.Healthy(HealthCheckTags.DeferredReadyDescription),
                tags: [HealthCheckTags.Ready]);

        return services;
    }

    public static WebApplication MapGovCloudHealthChecks(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapHealthChecks(LivePath, CreateOptions(HealthCheckTags.Live)).ExcludeFromDescription();
        app.MapHealthChecks(ReadyPath, CreateOptions(HealthCheckTags.Ready)).ExcludeFromDescription();

        return app;
    }

    private static HealthCheckOptions CreateOptions(string tag) =>
        new()
        {
            Predicate = registration => registration.Tags.Contains(tag),
            ResponseWriter = WriteResponseAsync,
        };

    private static Task WriteResponseAsync(HttpContext httpContext, HealthReport report)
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
                entry.Description,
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

    /// <summary>Reserved for the PostgreSQL check in stage 2. Not registered in stage 1.</summary>
    internal const string Database = "db";

    /// <summary>Reserved for the queue check in stage 2. Not registered in stage 1.</summary>
    internal const string Queue = "queue";

    internal const string DeferredReadyDescription =
        "بررسی‌های برچسب " + Database + " و " + Queue
        + " در مرحله ۲ ثبت می‌شوند. تا آن زمان آمادگی بدون پایگاه داده و صف سبز است.";
}

internal static class HealthCheckNames
{
    internal const string Process = "process";
    internal const string Dependencies = "dependencies";
}

internal sealed record HealthCheckDocument(
    string Status,
    IReadOnlyList<HealthCheckEntryDocument> Checks);

internal sealed record HealthCheckEntryDocument(
    string Name,
    string Status,
    string? Description,
    IReadOnlyList<string> Tags);
