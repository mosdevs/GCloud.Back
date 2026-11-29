using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Audit.Contracts;

/// <summary>
/// Accepted append. Hashes are lowercase hex of the 32-byte SHA-256 values stored as <c>bytea</c>.
/// </summary>
public sealed record AuditEventReceipt(
    Guid Id,
    Instant OccurredAt,
    long ChainSequence,
    string PreviousHashHex,
    string RecordHashHex);
