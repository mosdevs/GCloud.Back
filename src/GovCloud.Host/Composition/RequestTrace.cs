namespace GovCloud.Host;

/// <summary>
/// Request-scoped correlation id copied onto outbox rows (same string as Problem Details traceId).
/// </summary>
internal sealed class RequestTrace
{
    public string TraceId { get; set; } = string.Empty;
}
