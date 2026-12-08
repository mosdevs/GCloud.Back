using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Logging;

namespace GovCloud.Modules.Identity.Application;

public sealed class KeycloakRevocationProcessor(
    IKeycloakRevocationQueue queue,
    IKeycloakSessionRevoker revoker,
    IClock clock,
    ILogger<KeycloakRevocationProcessor> logger)
{
    public async Task ProcessDueAsync(CancellationToken cancellationToken)
    {
        foreach (var job in await queue.ClaimDueAsync(clock.UtcNow, cancellationToken))
        {
            try
            {
                await using var lease = await queue.AcquireLeaseAsync(job, cancellationToken);
                if (lease is null) continue;
                await revoker.RevokeAllSessionsAsync(job.Subject, cancellationToken);
                await queue.CompleteAsync(job, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                var delay = TimeSpan.FromSeconds(Math.Min(900, 5 * Math.Pow(2, Math.Min(job.AttemptCount, 8))));
                await queue.RetryAsync(job, new Instant(clock.UtcNow.UtcDateTimeOffset.Add(delay)), cancellationToken);
                logger.LogWarning("Keycloak session revocation will retry. UserAccountId={UserAccountId} Outcome={Outcome}", job.UserAccountId, "pending");
            }
        }
    }
}
