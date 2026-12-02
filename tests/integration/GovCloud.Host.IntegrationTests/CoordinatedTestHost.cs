using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GovCloud.Host.IntegrationTests;

internal sealed class CoordinatedTestHost(IHost inner) : IHost
{
    private readonly object _sync = new();
    private TaskCompletionSource? _stopped;
    private int _disposed;

    public IServiceProvider Services => inner.Services;

    internal static void Register(IServiceCollection services)
    {
        var descriptor = services.Last(service => service.ServiceType == typeof(IHost));
        var factory = descriptor.ImplementationFactory
            ?? throw new InvalidOperationException("The test host requires the default host factory registration.");
        services.Remove(descriptor);
        services.AddSingleton<IHost>(provider => new CoordinatedTestHost((IHost)factory(provider)));
    }

    public Task StartAsync(CancellationToken cancellationToken = default) => inner.StartAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        TaskCompletionSource completion;
        var initiate = false;
        lock (_sync)
        {
            if (_stopped is null)
            {
                ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
                _stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                initiate = true;
            }

            completion = _stopped;
        }

        if (initiate)
        {
            _ = CompleteStopAsync(completion, cancellationToken);
        }

        return completion.Task;
    }

    private async Task CompleteStopAsync(TaskCompletionSource completion, CancellationToken cancellationToken)
    {
        try
        {
            await inner.StopAsync(cancellationToken).ConfigureAwait(false);
            completion.TrySetResult();
        }
        catch (OperationCanceledException exception)
        {
            completion.TrySetCanceled(exception.CancellationToken);
        }
        catch (Exception exception)
        {
            completion.TrySetException(exception);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Task? stopped;
        lock (_sync)
        {
            stopped = _stopped?.Task;
        }

        try
        {
            stopped?.GetAwaiter().GetResult();
        }
        finally
        {
            inner.Dispose();
        }
    }
}
