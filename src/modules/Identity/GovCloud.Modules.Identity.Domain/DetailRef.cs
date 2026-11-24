namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// Probe row for detailed-data visibility checks (USR-01). Not persisted.
/// </summary>
public readonly record struct DetailRef(ScopeKind Kind, Guid TargetId);
