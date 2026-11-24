namespace GovCloud.Modules.Identity.Contracts;

public sealed record UserAccountView(
    Guid Id,
    string BusinessCode,
    string KeycloakSubjectId,
    string DisplayName,
    IReadOnlyList<RoleAssignmentView> Assignments);
