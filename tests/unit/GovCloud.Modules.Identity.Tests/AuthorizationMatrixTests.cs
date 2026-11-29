using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;

namespace GovCloud.Modules.Identity.Tests;

public sealed class AuthorizationMatrixTests
{
    [Fact]
    public void Base_matrix_matches_section_7_and_documented_extensions()
    {
        var failures = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void Expect(string roleCode, bool scoped, params Cell[] cells)
        {
            if (!seen.Add(roleCode))
            {
                failures.Add($"role checked twice: {roleCode}");
            }

            var expected = new HashSet<string>(StringComparer.Ordinal);
            foreach (var cell in cells)
            {
                foreach (var action in Parse(cell.Actions))
                {
                    var own = cell.OwnResult && action == AuthorizationAction.View;
                    expected.Add(Format(cell.Type, action, scoped, own));
                }
            }

            var actual = AuthorizationMatrix.Grants
                .Where(grant => string.Equals(grant.RoleCode, roleCode, StringComparison.Ordinal))
                .Select(Format)
                .ToHashSet(StringComparer.Ordinal);

            if (expected.SetEquals(actual))
            {
                return;
            }

            var missing = expected.Except(actual, StringComparer.Ordinal).OrderBy(item => item, StringComparer.Ordinal);
            var extra = actual.Except(expected, StringComparer.Ordinal).OrderBy(item => item, StringComparer.Ordinal);
            failures.Add(
                $"{roleCode} missing [{string.Join("; ", missing)}] extra [{string.Join("; ", extra)}]");
        }

        Expect(
            WellKnownRoleCodes.SteeringCommitteeMember,
            false,
            new Cell(AuthorizationResourceType.StrategicDashboard, "V"),
            new Cell(AuthorizationResourceType.PlanProgress, "V"),
            new Cell(AuthorizationResourceType.CostPayment, "V"),
            new Cell(AuthorizationResourceType.ContractObligation, "V"),
            new Cell(AuthorizationResourceType.RiskIssueAction, "V"),
            new Cell(AuthorizationResourceType.ChangeRequest, "A"),
            new Cell(AuthorizationResourceType.ContractorEvaluation, "V"),
            new Cell(AuthorizationResourceType.Document, "V"));

        Expect(
            WellKnownRoleCodes.ProgramManager,
            false,
            new Cell(AuthorizationResourceType.StrategicDashboard, "V"),
            new Cell(AuthorizationResourceType.PlanProgress, "VA"),
            new Cell(AuthorizationResourceType.CostPayment, "VAF"),
            new Cell(AuthorizationResourceType.ContractObligation, "VF"),
            new Cell(AuthorizationResourceType.RiskIssueAction, "VA"),
            new Cell(AuthorizationResourceType.ChangeRequest, "VA"),
            new Cell(AuthorizationResourceType.ContractorEvaluation, "VA"),
            new Cell(AuthorizationResourceType.Document, "V"),
            new Cell(AuthorizationResourceType.UsersAndConfiguration, "V"),
            new Cell(AuthorizationResourceType.AuditLog, "V"));

        Expect(
            WellKnownRoleCodes.SubprojectManager,
            true,
            new Cell(AuthorizationResourceType.PlanProgress, "VA"),
            new Cell(AuthorizationResourceType.CostPayment, "VAF"),
            new Cell(AuthorizationResourceType.ContractObligation, "VF"),
            new Cell(AuthorizationResourceType.RiskIssueAction, "VRA"),
            new Cell(AuthorizationResourceType.ChangeRequest, "VR"),
            new Cell(AuthorizationResourceType.ContractorEvaluation, "VR"),
            new Cell(AuthorizationResourceType.Document, "VR"));

        var expertCells = new[]
        {
            new Cell(AuthorizationResourceType.PlanProgress, "VR"),
            new Cell(AuthorizationResourceType.CostPayment, "VR"),
            new Cell(AuthorizationResourceType.ContractObligation, "VR"),
            new Cell(AuthorizationResourceType.RiskIssueAction, "VR"),
            new Cell(AuthorizationResourceType.ChangeRequest, "VR"),
            new Cell(AuthorizationResourceType.ContractorEvaluation, "VR"),
            new Cell(AuthorizationResourceType.Document, "VR"),
        };

        foreach (var role in RoleCatalog.Defaults)
        {
            if (role.Code.StartsWith("project_control.", StringComparison.Ordinal))
            {
                Expect(role.Code, true, expertCells);
            }
        }

        Expect(
            WellKnownRoleCodes.Supervisor,
            false,
            new Cell(AuthorizationResourceType.PlanProgress, "VA"),
            new Cell(AuthorizationResourceType.CostPayment, "VAF"),
            new Cell(AuthorizationResourceType.ContractObligation, "VF"),
            new Cell(AuthorizationResourceType.RiskIssueAction, "VR"),
            new Cell(AuthorizationResourceType.ChangeRequest, "V"),
            new Cell(AuthorizationResourceType.ContractorEvaluation, "VR"),
            new Cell(AuthorizationResourceType.Document, "V"));

        Expect(
            WellKnownRoleCodes.ContractorUser,
            true,
            new Cell(AuthorizationResourceType.PlanProgress, "R"),
            new Cell(AuthorizationResourceType.CostPayment, "R"),
            new Cell(AuthorizationResourceType.ContractObligation, "V"),
            new Cell(AuthorizationResourceType.RiskIssueAction, "VR"),
            new Cell(AuthorizationResourceType.ChangeRequest, "R"),
            new Cell(AuthorizationResourceType.ContractorEvaluation, "V", OwnResult: true),
            new Cell(AuthorizationResourceType.Document, "VR"));

        Expect(
            WellKnownRoleCodes.SystemAdministrator,
            false,
            new Cell(AuthorizationResourceType.UsersAndConfiguration, "VRM"),
            new Cell(AuthorizationResourceType.AuditLog, "V"));

        var auditorCells = Enum.GetValues<AuthorizationResourceType>()
            .Select(type => new Cell(type, "V"))
            .ToArray();
        Expect(WellKnownRoleCodes.Auditor, false, auditorCells);

        Expect(
            WellKnownRoleCodes.MachineAccount,
            true,
            new Cell(AuthorizationResourceType.PlanProgress, "VR"),
            new Cell(AuthorizationResourceType.CostPayment, "VR"),
            new Cell(AuthorizationResourceType.ContractObligation, "VR"),
            new Cell(AuthorizationResourceType.RiskIssueAction, "VR"),
            new Cell(AuthorizationResourceType.ChangeRequest, "VR"),
            new Cell(AuthorizationResourceType.Document, "VR"));

        Expect(
            WellKnownRoleCodes.ContractOwner,
            true,
            new Cell(AuthorizationResourceType.ContractObligation, "VR"),
            new Cell(AuthorizationResourceType.CostPayment, "V"),
            new Cell(AuthorizationResourceType.ChangeRequest, "V"));

        Expect(
            WellKnownRoleCodes.BeneficiaryRepresentative,
            true,
            new Cell(AuthorizationResourceType.Document, "VR"));

        var catalog = RoleCatalog.Defaults.Select(role => role.Code).ToHashSet(StringComparer.Ordinal);
        if (!catalog.SetEquals(seen))
        {
            failures.Add(
                "roles expected ["
                + string.Join(", ", catalog.OrderBy(code => code, StringComparer.Ordinal))
                + "] but checked ["
                + string.Join(", ", seen.OrderBy(code => code, StringComparer.Ordinal))
                + "]");
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void Export_is_ungranted_and_scope_flags_match_the_role_catalog()
    {
        Assert.DoesNotContain(AuthorizationMatrix.Grants, grant => grant.Action == AuthorizationAction.Export);
        Assert.DoesNotContain(AuthorizationMatrix.Grants, grant => grant.Action == AuthorizationAction.ExportConfidential);
        Assert.DoesNotContain(
            AuthorizationMatrix.Grants,
            grant => grant.RoleCode == WellKnownRoleCodes.SystemAdministrator && grant.Action == AuthorizationAction.Approve);
        Assert.DoesNotContain(
            AuthorizationMatrix.Grants,
            grant => grant.RoleCode == WellKnownRoleCodes.ContractOwner && grant.Action == AuthorizationAction.Approve);

        foreach (var grant in AuthorizationMatrix.Grants)
        {
            var role = RoleCatalog.Defaults.Single(item => item.Code == grant.RoleCode);
            Assert.Equal(role.RequiresExplicitScope, grant.RequiresExplicitScope);
            Assert.Equal(PermissionCode(grant.Action), grant.PermissionCode);
        }

        var keys = AuthorizationMatrix.Grants
            .Select(grant => (grant.RoleCode, grant.ResourceType, grant.Action))
            .ToArray();
        Assert.Equal(keys.Length, keys.Distinct().Count());
    }

    private static IReadOnlyList<AuthorizationAction> Parse(string actions)
    {
        var parsed = new List<AuthorizationAction>(actions.Length);
        foreach (var symbol in actions)
        {
            parsed.Add(symbol switch
            {
                'V' => AuthorizationAction.View,
                'R' => AuthorizationAction.Register,
                'A' => AuthorizationAction.Approve,
                'M' => AuthorizationAction.ManageAccounts,
                'F' => AuthorizationAction.ViewFinancialFields,
                _ => throw new InvalidOperationException($"Unknown action symbol '{symbol}'."),
            });
        }

        return parsed;
    }

    private static string Format(AuthorizationResourceType type, AuthorizationAction action, bool scoped, bool own) =>
        $"{type}|{action}|{PermissionCode(action)}|scope:{scoped}|own:{own}";

    private static string Format(AuthorizationGrant grant) =>
        $"{grant.ResourceType}|{grant.Action}|{grant.PermissionCode}|scope:{grant.RequiresExplicitScope}|own:{grant.RequiresOwnResult}";

    private static string PermissionCode(AuthorizationAction action) => action switch
    {
        AuthorizationAction.View => WellKnownPermissionCodes.RecordView,
        AuthorizationAction.Register => WellKnownPermissionCodes.RecordRegister,
        AuthorizationAction.Approve => WellKnownPermissionCodes.WorkflowApprove,
        AuthorizationAction.Export => WellKnownPermissionCodes.RecordExport,
        AuthorizationAction.ManageAccounts => WellKnownPermissionCodes.AccountManage,
        AuthorizationAction.ViewFinancialFields => WellKnownPermissionCodes.RecordViewFinancial,
        AuthorizationAction.ExportConfidential => WellKnownPermissionCodes.RecordExportConfidential,
        _ => throw new InvalidOperationException($"No permission code for {action}."),
    };

    private readonly record struct Cell(AuthorizationResourceType Type, string Actions, bool OwnResult = false);
}
