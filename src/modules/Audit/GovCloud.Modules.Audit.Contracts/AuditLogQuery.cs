namespace GovCloud.Modules.Audit.Contracts;

public sealed record AuditLogQuery(
    DateTimeOffset From,
    DateTimeOffset To,
    Guid? ActorId = null,
    string? Action = null,
    long AfterSequence = 0,
    int Limit = 100);

/// <summary>Trusted access predicate built by the authorized application caller, never bound from HTTP.</summary>
public sealed record AuditLogAccess(Guid? SubprojectId, bool Global, IReadOnlyList<string> Classifications);

public sealed record AuditLogEntry(
    Guid Id,
    long Sequence,
    DateTimeOffset OccurredAt,
    Guid ActorId,
    string Action,
    string EntityType,
    Guid? EntityId,
    Guid? SubprojectId,
    string Classification);

public sealed record AuditLogPage(IReadOnlyList<AuditLogEntry> Items, long? NextSequence);
