using Microsoft.Extensions.Logging;

namespace GovCloud.SharedKernel.Classification;

/// <summary>
/// Wraps one <see cref="ILoggerProvider"/> and redacts ACC-03 names before the inner provider writes.
/// </summary>
public sealed class RedactingLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    private readonly ILoggerProvider _inner;
    private readonly bool _ownsInner;
    private bool _disposed;

    public RedactingLoggerProvider(ILoggerProvider inner) : this(inner, ownsInner: true)
    {
    }

    internal RedactingLoggerProvider(ILoggerProvider inner, bool ownsInner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
        _ownsInner = ownsInner;
    }

    public ILogger CreateLogger(string categoryName) =>
        new RedactingLogger(_inner.CreateLogger(categoryName));

    public void SetScopeProvider(IExternalScopeProvider scopeProvider)
    {
        if (_inner is ISupportExternalScope scoped)
        {
            scoped.SetScopeProvider(scopeProvider);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_ownsInner)
        {
            _inner.Dispose();
        }
    }
}
