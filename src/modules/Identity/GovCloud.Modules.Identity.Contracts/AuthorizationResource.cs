namespace GovCloud.Modules.Identity.Contracts;

/// <summary>
/// Resource context for one authorization check. The id alone never grants access.
/// Scope attributes are the program, subproject, and contract the row belongs to
/// (<see cref="ScopeKindDto"/> plus that kind's id). Copy them from the entity.
/// Callers must not choose which id to send based on the user's role.
/// A program-scoped role matches <see cref="ProgramId"/> only. Omitting it denies that role
/// (an empty parent is not all programs). Classification and financial redaction are P062.
/// </summary>
public sealed record AuthorizationResource(
    AuthorizationResourceType Type,
    Guid ResourceId,
    Guid? ProgramId = null,
    Guid? SubprojectId = null,
    Guid? ContractId = null,
    Guid? OwnerAccountId = null);
