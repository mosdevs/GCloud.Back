namespace GovCloud.Modules.Identity.Contracts;

public sealed record RoleAssignmentView(
    Guid AssignmentId,
    Guid RoleDefinitionId,
    string RoleCode,
    bool RequiresExplicitScope,
    ScopeKindDto ScopeKind,
    IReadOnlyList<Guid> ScopeIds,
    bool GrantsDetailedDataAccess,
    long Version = 1);
