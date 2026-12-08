using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Application;

public sealed record KeycloakRevocationJob(Guid UserAccountId, string Subject, int AttemptCount);

public interface IKeycloakRevocationQueue
{
    Task<IReadOnlyList<KeycloakRevocationJob>> ClaimDueAsync(Instant now, CancellationToken cancellationToken);
    Task<IAsyncDisposable?> AcquireLeaseAsync(KeycloakRevocationJob job, CancellationToken cancellationToken);
    Task CompleteAsync(KeycloakRevocationJob job, CancellationToken cancellationToken);
    Task RetryAsync(KeycloakRevocationJob job, Instant nextAttempt, CancellationToken cancellationToken);
}
