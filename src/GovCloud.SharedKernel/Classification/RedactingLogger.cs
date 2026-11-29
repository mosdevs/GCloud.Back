using Microsoft.Extensions.Logging;

namespace GovCloud.SharedKernel.Classification;

/// <summary>
/// Forwards log calls after <see cref="SensitiveFinancialFieldRedactor"/> replaces ACC-03 values.
/// String messages that embed a secret without a structured key of those names are not scrubbed.
/// </summary>
public sealed class RedactingLogger : ILogger
{
    private readonly ILogger _inner;

    public RedactingLogger(ILogger inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        if (SensitiveFinancialFieldRedactor.TryRedact(state, out var redacted) && redacted is not null)
        {
            return _inner.BeginScope(redacted);
        }

        return _inner.BeginScope(state);
    }

    public bool IsEnabled(LogLevel logLevel) => _inner.IsEnabled(logLevel);

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (SensitiveFinancialFieldRedactor.TryRedact(state, out var redacted)
            && redacted is IReadOnlyList<KeyValuePair<string, object?>> pairs)
        {
            _inner.Log(
                logLevel,
                eventId,
                pairs,
                exception,
                static (redactedState, _) => SensitiveFinancialFieldRedactor.Format(redactedState));
            return;
        }

        _inner.Log(logLevel, eventId, state, exception, formatter);
    }
}
