using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Audit.Contracts;

/// <summary>
/// Input for one append to <c>audit.events</c>. The writer assigns the id, chain position, and hashes.
/// </summary>
/// <param name="ActorId">Account that performed the action.</param>
/// <param name="ActiveRole">Stable role code active for the action, for example <c>auditor</c>.</param>
/// <param name="Action">Stable action code. Not a free-text sentence.</param>
/// <param name="EntityType">Stable entity type code, for example <c>lab.note</c>.</param>
/// <param name="EntityId">Target entity. Null when the action has no single row.</param>
/// <param name="SubprojectId">Subproject scope. Null when the action is not tied to one subproject.</param>
/// <param name="ClassificationCode">Stable code or accepted Persian label. The stored value is the stable code.</param>
/// <param name="ClientIp">Client address. Null when it is unknown.</param>
/// <param name="TraceId">Request trace id. Null when the caller has none.</param>
/// <param name="Changes">Field summary. Empty when the action has no field diff.</param>
/// <param name="OccurredAt">UTC event time. Null uses the clock. Stored at PostgreSQL microsecond precision.</param>
public sealed record AuditEventDraft(
    Guid ActorId,
    string ActiveRole,
    string Action,
    string EntityType,
    Guid? EntityId,
    Guid? SubprojectId,
    string ClassificationCode,
    string? ClientIp,
    string? TraceId,
    IReadOnlyList<AuditChangeField> Changes,
    Instant? OccurredAt = null);
