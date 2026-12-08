namespace GovCloud.Modules.Identity.Contracts;

/// <summary>Trusted policy row loaded from the local store for this request.</summary>
public sealed record AuthorizationPolicyGrant(
    string RoleCode,
    AuthorizationResourceType ResourceType,
    AuthorizationAction Action,
    bool RequiresExplicitScope,
    bool RequiresOwnResult,
    Guid? OwnerProgramId = null);
