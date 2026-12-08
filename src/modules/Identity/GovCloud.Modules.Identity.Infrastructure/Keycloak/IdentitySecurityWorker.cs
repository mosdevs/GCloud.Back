using GovCloud.Modules.Identity.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Identity.Infrastructure;

internal sealed class IdentitySecurityWorker(IServiceScopeFactory scopes, IOptions<KeycloakAdminOptions> options, ILogger<IdentitySecurityWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            if (!KeycloakAdminHttp.IsRemoteAdminConfigured(options.Value))
            {
                logger.LogWarning("Identity remote security recovery is unavailable. Outcome={Outcome}", "keycloak-admin-disabled");
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                continue;
            }

            await using var scope = scopes.CreateAsyncScope();
            await RunAsync(() => scope.ServiceProvider.GetRequiredService<KeycloakRevocationProcessor>().ProcessDueAsync(stoppingToken), "session-revocation", stoppingToken);
            await RunAsync(() => scope.ServiceProvider.GetRequiredService<Persistence.NpgsqlSingleSessionRevocation>().ProcessDueAsync(stoppingToken), "single-session-revocation", stoppingToken);
            await RunAsync(() => scope.ServiceProvider.GetRequiredService<KeycloakSecurityEventImporter>().ImportAsync(stoppingToken), "security-event-import", stoppingToken);
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }

    private async Task RunAsync(Func<Task> action, string operation, CancellationToken cancellationToken)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // External response bodies, subject identifiers and credentials must not be logged.
            logger.LogWarning("Identity security recovery failed. Operation={Operation} Outcome={Outcome}", operation, "retry-pending");
        }
    }
}
