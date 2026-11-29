namespace GovCloud.Modules.Identity.Contracts;

/// <summary>
/// Resource context for one authorization check. The id alone never grants access.
/// Scope attributes are the program, subproject, and contract the row belongs to
/// (<see cref="ScopeKindDto"/> plus that kind's id). Copy them from the entity.
/// Callers must not choose which id to send based on the user's role.
/// A program-scoped role matches <see cref="ProgramId"/> only. Omitting it denies that role
/// (an empty parent is not all programs).
/// <see cref="ClassificationCode"/> is the row's stable code (<c>normal</c>, <c>internal</c>, <c>confidential</c>)
/// or its Persian label. Export of confidential data requires <c>record.export_confidential</c>
/// and does not follow <c>record.export</c>. Field omission is applied by the read path, not by this type.
/// </summary>
public sealed record AuthorizationResource(
    AuthorizationResourceType Type,
    Guid ResourceId,
    Guid? ProgramId = null,
    Guid? SubprojectId = null,
    Guid? ContractId = null,
    Guid? OwnerAccountId = null,
    string? ClassificationCode = null);
