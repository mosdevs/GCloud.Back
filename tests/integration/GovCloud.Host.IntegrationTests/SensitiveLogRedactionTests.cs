using GovCloud.SharedKernel.Classification;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GovCloud.Host.IntegrationTests;

public sealed class SensitiveLogRedactionTests
{
    private const string Secret = "918273645.55";

    [Fact]
    public void Host_log_pipeline_omits_sensitive_financial_values()
    {
        var sink = new CaptureProvider();
        var services = new ServiceCollection();
        services.AddLogging(logging =>
        {
            logging.AddProvider(sink);
            logging.AddSensitiveFinancialFieldRedaction();
        });

        using var provider = services.BuildServiceProvider();
        var logger = provider.GetRequiredService<ILogger<SensitiveLogRedactionTests>>();
        logger.LogInformation(
            "request {contract.amount} {payment.amount} {guarantee.amount} {amount} {SubprojectId}",
            Secret,
            Secret,
            Secret,
            "SAFE-AMOUNT",
            "sub-a");

        var written = string.Join('\n', sink.Texts);
        Assert.DoesNotContain(Secret, written, StringComparison.Ordinal);
        Assert.Contains("SAFE-AMOUNT", written, StringComparison.Ordinal);
        Assert.Contains("sub-a", written, StringComparison.Ordinal);
        Assert.Contains(SensitiveFinancialFieldRedactor.RedactedValue, written, StringComparison.Ordinal);
    }

    private sealed class CaptureProvider : ILoggerProvider
    {
        public List<string> Texts { get; } = [];

        public ILogger CreateLogger(string categoryName) => new CaptureLogger(this);

        public void Dispose()
        {
        }

        private sealed class CaptureLogger(CaptureProvider owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                owner.Texts.Add(formatter(state, exception));
                if (state is not IReadOnlyList<KeyValuePair<string, object?>> pairs)
                {
                    return;
                }

                foreach (var pair in pairs)
                {
                    owner.Texts.Add(pair.Value?.ToString() ?? string.Empty);
                }
            }
        }
    }
}
