namespace GovCloud.Modules.Identity.Contracts;

public sealed record PolicyRuleInput(AuthorizationResourceType ResourceType, AuthorizationAction Action, bool RequiresOwnResult = false);
public sealed record ManagedRoleInput(string Code, string DisplayName, bool RequiresExplicitScope, IReadOnlyList<PolicyRuleInput> Rules);
public sealed record ManagedRoleUpdate(long ExpectedVersion, string DisplayName, bool IsActive, IReadOnlyList<PolicyRuleInput> Rules);
public sealed record ManagedRoleView(Guid Id, string Code, string DisplayName, Guid? OwnerProgramId, bool RequiresExplicitScope,
    bool IsActive, long Version, IReadOnlyList<PolicyRuleInput> Rules);
public sealed record ManagedAssignmentInput(Guid RoleId, ScopeKindDto ScopeKind, IReadOnlyList<Guid> ScopeIds,
    Guid? ExpectedAssignmentId = null, DateTimeOffset? StartsAt = null, DateTimeOffset? ExpiresAt = null, string? Reason = null,
    long ExpectedVersion = 1);
