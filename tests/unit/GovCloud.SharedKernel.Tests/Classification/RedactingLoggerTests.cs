using GovCloud.SharedKernel.Classification;
using Microsoft.Extensions.Logging;

namespace GovCloud.SharedKernel.Tests.Classification;

public sealed class RedactingLoggerTests
{
    [Fact]
    public void Log_strips_financial_values_from_state_and_the_rendered_message()
    {
        var capture = new CaptureLogger();
        var logger = new RedactingLogger(capture);
        var state = new List<KeyValuePair<string, object?>>
        {
            new("contract.amount", "CONTRACT-SECRET"),
            new("payment.amount", "PAYMENT-SECRET"),
            new("guarantee.amount", "GUARANTEE-SECRET"),
            new("amount", "SAFE-AMOUNT"),
            new("title", "visible-title"),
            new("{OriginalFormat}", "c={contract.amount} p={payment.amount} g={guarantee.amount} a={amount} t={title}"),
        };

        logger.Log(LogLevel.Information, default, state, exception: null, (_, _) => "unused");

        Assert.DoesNotContain("CONTRACT-SECRET", capture.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("PAYMENT-SECRET", capture.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("GUARANTEE-SECRET", capture.Message, StringComparison.Ordinal);
        Assert.Contains(SensitiveFinancialFieldRedactor.RedactedValue, capture.Message, StringComparison.Ordinal);
        Assert.Contains("SAFE-AMOUNT", capture.Message, StringComparison.Ordinal);
        Assert.Contains("visible-title", capture.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("CONTRACT-SECRET", Dump(capture.State), StringComparison.Ordinal);
    }

    [Fact]
    public void BeginScope_redacts_a_dictionary_of_financial_names()
    {
        var capture = new CaptureLogger();
        var logger = new RedactingLogger(capture);
        var scope = new Dictionary<string, object>
        {
            ["contract.amount"] = "CONTRACT-SECRET",
            ["title"] = "visible-title",
        };

        using var scopeHandle = logger.BeginScope(scope);
        _ = scopeHandle;

        Assert.DoesNotContain("CONTRACT-SECRET", Dump(capture.State), StringComparison.Ordinal);
        Assert.Contains("visible-title", Dump(capture.State), StringComparison.Ordinal);
        Assert.Contains(SensitiveFinancialFieldRedactor.RedactedValue, Dump(capture.State), StringComparison.Ordinal);
    }

    [Fact]
    public void Provider_forwards_redacted_state_to_the_inner_logger()
    {
        var inner = new CaptureProvider();
        using var provider = new RedactingLoggerProvider(inner);
        var logger = provider.CreateLogger("test");
        logger.Log(
            LogLevel.Information,
            default,
            new Dictionary<string, object?> { ["payment.amount"] = "PAYMENT-SECRET", ["title"] = "visible-title" },
            exception: null,
            (_, _) => "unused");

        Assert.DoesNotContain("PAYMENT-SECRET", Dump(inner.Logger.State), StringComparison.Ordinal);
        Assert.Contains("visible-title", Dump(inner.Logger.State), StringComparison.Ordinal);
    }

    private static string Dump(object? state)
    {
        if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
        {
            return string.Join("|", pairs.Select(pair => pair.Key + "=" + pair.Value));
        }

        return state?.ToString() ?? string.Empty;
    }

    private sealed class CaptureProvider : ILoggerProvider
    {
        public CaptureLogger Logger { get; } = new();

        public ILogger CreateLogger(string categoryName) => Logger;

        public void Dispose()
        {
        }
    }

    private sealed class CaptureLogger : ILogger
    {
        public object? State { get; private set; }

        public string Message { get; private set; } = string.Empty;

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
        {
            State = state;
            return NullScope.Instance;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            State = state;
            Message = formatter(state, exception);
        }
    }

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();

        public void Dispose()
        {
        }
    }
}
