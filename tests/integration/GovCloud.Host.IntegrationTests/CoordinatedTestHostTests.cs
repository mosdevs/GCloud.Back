using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GovCloud.Host.IntegrationTests;

public sealed class CoordinatedTestHostTests
{
    [Fact]
    public async Task Shutdown_completion_does_not_require_the_callers_synchronization_context()
    {
        var context = new UnpumpedContext();
        var original = SynchronizationContext.Current;
        var inner = new ControlledHost();
        var host = new CoordinatedTestHost(inner);
        Task stopping;
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            stopping = host.StopAsync();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(original);
        }

        inner.Release.TrySetResult();
        await stopping.WaitAsync(TimeSpan.FromSeconds(5));
        host.Dispose();
        Assert.Equal(0, context.PostCount);
        Assert.Equal(1, inner.DisposeCalls);
    }

    [Fact]
    public async Task Concurrent_shutdown_callers_share_completion_and_disposal_waits_for_shutdown()
    {
        var inner = new ControlledHost();
        var host = new CoordinatedTestHost(inner);
        var first = host.StopAsync();
        var second = host.StopAsync();
        Assert.Same(first, second);
        Assert.Equal(1, inner.StopCalls);
        var disposing = Task.Run(host.Dispose);
        inner.Release.TrySetResult();
        await Task.WhenAll(first, second, disposing).WaitAsync(TimeSpan.FromSeconds(5));
        host.Dispose();
        Assert.Equal(1, inner.DisposeCalls);
        Assert.True(inner.StopCompleted);
    }

    [Fact]
    public async Task Shutdown_failure_remains_visible_and_resources_are_disposed_once()
    {
        var inner = new ControlledHost();
        var host = new CoordinatedTestHost(inner);
        var stopping = host.StopAsync();
        inner.Release.TrySetException(new InvalidOperationException("shutdown failure"));
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await stopping);
        Assert.Throws<InvalidOperationException>(host.Dispose);
        Assert.Equal(1, inner.DisposeCalls);
        host.Dispose();
        Assert.Equal(1, inner.DisposeCalls);
    }

    private sealed class ControlledHost : IHost
    {
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int StopCalls { get; private set; }
        public int DisposeCalls { get; private set; }
        public bool StopCompleted { get; private set; }
        public IServiceProvider Services { get; } = new ServiceCollection().BuildServiceProvider();
        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public async Task StopAsync(CancellationToken cancellationToken = default)
        {
            StopCalls++;
            try
            {
                await Release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                StopCompleted = true;
            }
        }

        public void Dispose()
        {
            Assert.True(StopCompleted);
            DisposeCalls++;
            ((IDisposable)Services).Dispose();
        }
    }

    private sealed class UnpumpedContext : SynchronizationContext
    {
        public int PostCount;
        public override void Post(SendOrPostCallback callback, object? state) => Interlocked.Increment(ref PostCount);
    }
}
