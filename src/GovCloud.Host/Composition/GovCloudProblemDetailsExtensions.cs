using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace GovCloud.Host;

internal static class GovCloudProblemDetailsExtensions
{
    public static IServiceCollection AddGovCloudProblemDetails(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = PersianProblemDetails.Customize;
        });
        services.AddExceptionHandler<UnhandledExceptionHandler>();
        services.Configure<RouteHandlerOptions>(options =>
        {
            // Binding failures must reach the exception handler in every environment.
            // The handler keeps the client status and drops the exception text.
            options.ThrowOnBadRequest = true;
        });

        return services;
    }

    public static WebApplication UseGovCloudProblemDetails(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // No developer exception page: stack traces and raw exception text stay off the wire.
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        return app;
    }
}
