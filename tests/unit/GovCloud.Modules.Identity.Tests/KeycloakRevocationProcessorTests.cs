using GovCloud.Modules.Identity.Application;
using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Logging.Abstractions;

namespace GovCloud.Modules.Identity.Tests;

public sealed class KeycloakRevocationProcessorTests
{
    private static readonly Instant Now = Instant.FromUnixTimeMilliseconds(1_795_000_000_000);

    [Fact]
    public async Task Invalidated_lease_cannot_revoke_sessions_after_reactivation()
    {
        var queue = new Queue { LeaseAllowed = false };
        var revoker = new Revoker();
        await new KeycloakRevocationProcessor(queue, revoker, new FixedClock(Now), NullLogger<KeycloakRevocationProcessor>.Instance)
            .ProcessDueAsync(CancellationToken.None);
        Assert.Equal(0, revoker.Calls);
        Assert.False(queue.Completed);
        Assert.Equal(default, queue.Next);
    }

    [Fact]
    public async Task Failed_remote_logout_stays_pending_then_a_later_pass_completes_it()
    {
        var queue = new Queue();
        var revoker = new Revoker { Fail = true };
        var processor = new KeycloakRevocationProcessor(queue, revoker, new FixedClock(Now), NullLogger<KeycloakRevocationProcessor>.Instance);
        await processor.ProcessDueAsync(CancellationToken.None);
        Assert.False(queue.Completed);
        Assert.True(queue.Next > Now);
        revoker.Fail = false;
        await processor.ProcessDueAsync(CancellationToken.None);
        Assert.True(queue.Completed);
        Assert.Equal(2, revoker.Calls);
    }

    [Fact]
    public async Task Cancellation_does_not_acknowledge_remote_work()
    {
        var queue = new Queue();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var processor = new KeycloakRevocationProcessor(queue, new Revoker(), new FixedClock(Now), NullLogger<KeycloakRevocationProcessor>.Instance);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => processor.ProcessDueAsync(cancellation.Token));
        Assert.False(queue.Completed);
    }

    private sealed class Queue : IKeycloakRevocationQueue
    {
        public bool Completed { get; private set; }
        public Instant Next { get; private set; }
        public bool LeaseAllowed { get; set; } = true;
        public Task<IAsyncDisposable?> AcquireLeaseAsync(KeycloakRevocationJob job, CancellationToken cancellationToken) =>
            Task.FromResult<IAsyncDisposable?>(LeaseAllowed ? new Lease() : null);
        private sealed class Lease : IAsyncDisposable
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
        public Task<IReadOnlyList<KeycloakRevocationJob>> ClaimDueAsync(Instant now, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<KeycloakRevocationJob>>([new(Guid.NewGuid(), "subject", 1)]);
        public Task CompleteAsync(KeycloakRevocationJob job, CancellationToken cancellationToken)
        {
            Completed = true;
            return Task.CompletedTask;
        }

        public Task RetryAsync(KeycloakRevocationJob job, Instant nextAttempt, CancellationToken cancellationToken)
        {
            Next = nextAttempt;
            return Task.CompletedTask;
        }
    }

    private sealed class Revoker : IKeycloakSessionRevoker
    {
        public bool Fail { get; set; }
        public int Calls { get; private set; }
        public Task RevokeAllSessionsAsync(string keycloakSubjectId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;
            return Fail ? Task.FromException(new HttpRequestException("unavailable")) : Task.CompletedTask;
        }
    }
}
