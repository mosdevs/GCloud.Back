namespace GovCloud.Modules.Audit.Application;

/// <summary>
/// Non-sensitive audit summary sent to the SIEM gateway.
/// Change summaries, secrets, tokens, and document text are not included.
/// </summary>
public sealed record SiemExportPayload(
    Guid EventId,
    string OccurredAt,
    long ChainSequence,
    Guid ActorId,
    string Action,
    string EntityType,
    Guid? EntityId,
    Guid? SubprojectId,
    string PreviousHashHex,
    string RecordHashHex,
    string? TraceId);
