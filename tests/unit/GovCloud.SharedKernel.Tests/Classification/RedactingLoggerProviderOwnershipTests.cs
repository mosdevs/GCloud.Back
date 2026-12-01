using GovCloud.SharedKernel.Classification;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GovCloud.SharedKernel.Tests.Classification;

public sealed class RedactingLoggerProviderOwnershipTests
{
    [Fact]
    public void Disposing_one_container_does_not_dispose_shared_instance_provider()
    {
        using var shared = new TrackingProvider();
        using var first = CreateContainer(shared);
        using var second = CreateContainer(shared);
        _ = first.GetRequiredService<ILoggerFactory>().CreateLogger("first");
        var survivingLogger = second.GetRequiredService<ILoggerFactory>().CreateLogger("second");

        first.Dispose();
        survivingLogger.LogInformation("Payment {payment.amount}; title {title}", "SECRET", "visible");

        Assert.Equal(0, shared.DisposeCount);
        Assert.DoesNotContain("SECRET", shared.LastMessage, StringComparison.Ordinal);
        Assert.Contains("visible", shared.LastMessage, StringComparison.Ordinal);
        Assert.Contains(SensitiveFinancialFieldRedactor.RedactedValue, shared.LastMessage, StringComparison.Ordinal);
        second.Dispose();
        Assert.Equal(0, shared.DisposeCount);
    }

    [Fact]
    public void Factory_created_provider_is_disposed_once_with_its_container()
    {
        var inner = new TrackingProvider();
        var services = new ServiceCollection();
        services.AddLogging(logging =>
        {
            logging.ClearProviders();
            logging.Services.AddSingleton<ILoggerProvider>(_ => inner);
            logging.AddSensitiveFinancialFieldRedaction();
        });
        var container = services.BuildServiceProvider();
        _ = container.GetRequiredService<ILoggerFactory>().CreateLogger("test");

        container.Dispose();
        container.Dispose();

        Assert.Equal(1, inner.DisposeCount);
    }

    [Fact]
    public void Type_created_provider_is_disposed_with_its_container()
    {
        var services = new ServiceCollection();
        services.AddLogging(logging =>
        {
            logging.ClearProviders();
            logging.Services.AddSingleton<ILoggerProvider, TrackingProvider>();
            logging.AddSensitiveFinancialFieldRedaction();
        });
        var container = services.BuildServiceProvider();
        var wrapper = container.GetServices<ILoggerProvider>().Single();
        var logger = wrapper.CreateLogger("test");
        container.Dispose();

        Assert.Throws<ObjectDisposedException>(() => logger.LogInformation("After disposal"));
    }

    private static ServiceProvider CreateContainer(TrackingProvider provider)
    {
        var services = new ServiceCollection();
        services.AddLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddProvider(provider);
            logging.AddSensitiveFinancialFieldRedaction();
        });
        return services.BuildServiceProvider();
    }

    public sealed class TrackingProvider : ILoggerProvider
    {
        public int DisposeCount { get; private set; }
        public string LastMessage { get; private set; } = string.Empty;
        public ILogger CreateLogger(string categoryName) => new TrackingLogger(this);
        public void Dispose() => DisposeCount++;

        private sealed class TrackingLogger(TrackingProvider owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
                Exception? exception, Func<TState, Exception?, string> formatter)
            {
                ObjectDisposedException.ThrowIf(owner.DisposeCount > 0, owner);
                owner.LastMessage = formatter(state, exception);
            }
        }
    }
}
