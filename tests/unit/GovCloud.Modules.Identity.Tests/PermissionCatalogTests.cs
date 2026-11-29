using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Tests;

public sealed class PermissionCatalogTests
{
    private static readonly Guid ActorId = Guid.Parse("019a0000-0000-7000-8000-0000000000e5");

    private readonly FixedClock _clock = new(Instant.FromUtc(new DateTime(2026, 11, 28, 8, 0, 0, DateTimeKind.Utc)));

    [Fact]
    public void Definitions_include_workflow_approve_and_create()
    {
        Assert.Contains(
            PermissionCatalog.Definitions,
            item => item.Code == WellKnownPermissionCodes.WorkflowApprove);
        Assert.Equal(7, PermissionCatalog.Definitions.Count);
        Assert.Contains(
            PermissionCatalog.Definitions,
            item => item.Code == WellKnownPermissionCodes.RecordViewFinancial);
        Assert.Contains(
            PermissionCatalog.Definitions,
            item => item.Code == WellKnownPermissionCodes.RecordExportConfidential);

        var created = PermissionCatalog.CreateDefinitions(_clock, ActorId);
        Assert.True(created.IsSuccess);
        Assert.Equal(
            PermissionCatalog.Definitions.Select(item => item.Code).OrderBy(code => code, StringComparer.Ordinal),
            created.Value.Select(permission => permission.Code).OrderBy(code => code, StringComparer.Ordinal));
    }

    [Fact]
    public void Workflow_approve_grants_the_five_approver_roles_and_not_system_administrator()
    {
        var roles = RoleCatalog.CreateDefaults(_clock, ActorId).Value
            .ToDictionary(role => role.Code, StringComparer.Ordinal);
        var approve = PermissionCatalog.CreateDefinitions(_clock, ActorId).Value
            .Single(permission => permission.Code == WellKnownPermissionCodes.WorkflowApprove);

        var grants = PermissionCatalog.CreateWorkflowApproveGrants(_clock, ActorId, roles, approve);
        Assert.True(grants.IsSuccess);
        Assert.Equal(5, grants.Value.Count);
        Assert.Equal(
            MfaRequirement.ApproverRoleCodes.OrderBy(code => code, StringComparer.Ordinal),
            grants.Value.Select(grant => grant.RoleCode).OrderBy(code => code, StringComparer.Ordinal));
        Assert.DoesNotContain(grants.Value, grant => grant.RoleCode == WellKnownRoleCodes.SystemAdministrator);
        Assert.All(grants.Value, grant =>
        {
            Assert.Equal(WellKnownPermissionCodes.WorkflowApprove, grant.PermissionCode);
            Assert.Equal($"{grant.RoleCode}:{grant.PermissionCode}", grant.BusinessCode);
            Assert.Equal(approve.Id, grant.PermissionDefinitionId);
        });
    }

    [Fact]
    public void Workflow_approve_rejects_a_different_permission_and_a_missing_role()
    {
        var roles = RoleCatalog.CreateDefaults(_clock, ActorId).Value
            .ToDictionary(role => role.Code, StringComparer.Ordinal);
        var view = PermissionCatalog.CreateDefinitions(_clock, ActorId).Value
            .Single(permission => permission.Code == WellKnownPermissionCodes.RecordView);

        var wrong = PermissionCatalog.CreateWorkflowApproveGrants(_clock, ActorId, roles, view);
        Assert.Equal(IdentityErrors.PermissionCodeInvalidCode, wrong.Error.Code);

        roles.Remove(WellKnownRoleCodes.Supervisor);
        var approve = PermissionCatalog.CreateDefinitions(_clock, ActorId).Value
            .Single(permission => permission.Code == WellKnownPermissionCodes.WorkflowApprove);
        var missing = Assert.Throws<InvalidOperationException>(() =>
            PermissionCatalog.CreateWorkflowApproveGrants(_clock, ActorId, roles, approve));
        Assert.Contains(WellKnownRoleCodes.Supervisor, missing.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("approve")]
    [InlineData("Workflow.approve")]
    [InlineData("workflow.")]
    public void Permission_code_must_be_dotted_lowercase(string code)
    {
        var created = PermissionDefinition.Create(_clock, ActorId, code, "نام");
        Assert.Equal(IdentityErrors.PermissionCodeInvalidCode, created.Error.Code);
    }
}
