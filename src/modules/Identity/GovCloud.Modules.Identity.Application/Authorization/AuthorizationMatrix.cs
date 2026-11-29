using System.Collections.Frozen;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;

namespace GovCloud.Modules.Identity.Application.Authorization;

/// <summary>
/// Default grants from requirements matrix §7 (plan stage 6 / P060). This table is the decision source of truth.
/// <see cref="PermissionCatalog"/> still seeds permission definitions and the P055 workflow.approve role link
/// (who may ever be an approver, for MFA). Those rows are not consulted here: a role can be on that list and
/// still be denied for a module the matrix does not mark with approve (steering on plan progress, contract owner).
/// Starred roles (<see cref="AuthorizationGrant.RequiresExplicitScope"/>) match only an assignment scope id.
/// An empty scope list is no data. Non-starred matrix roles match <see cref="ScopeKindDto.Program"/> only.
/// <see cref="AuthorizationAction.Export"/> and <see cref="AuthorizationAction.ExportConfidential"/> are both unggranted.
/// Confidential export stays denied until an explicit grant exists.
/// Extra access with an expiry is not a matrix cell. <see cref="AuthorizationSubjectComposer"/> copies only active grants.
/// <see cref="AuthorizationAction.ViewFinancialFields"/> is only on cost and contract, and only for the program manager,
/// subproject manager, and supervisor. Other roles that can view those modules do not receive amounts (ACC-03).
/// </summary>
/// <remarks>
/// <para>
/// Contract owner is not a matrix column. P060 is conservative: contract-scoped view and register on
/// contract obligations, and view only on cost and change. No workflow.approve, even though P055 lists
/// the role for MFA. Stage 9 BPMN may add an approval step later; it is not implied here.
/// </para>
/// <para>
/// Beneficiary representative: view and register on <see cref="AuthorizationResourceType.Document"/>
/// inside the assigned subproject or contract (deliverable-like row). Every other module is denied.
/// </para>
/// <para>
/// Project-control role codes share the expert column (view and register, scoped, no approve).
/// </para>
/// <para>
/// Machine account: view and register, scoped, on plan, cost, contract, risk, change, and documents.
/// Never approve, never account.manage, never the strategic dashboard, users, audit, or evaluations.
/// </para>
/// <para>
/// Auditor: view every module when a program assignment exists. <see cref="AuthorizationDecisionService"/>
/// still denies that view outside the mission window. Auditor does not receive financial amounts or confidential export.
/// </para>
/// <para>
/// Users and configuration, system administrator: matrix view + register (ث), and the RBAC verb
/// <see cref="AuthorizationAction.ManageAccounts"/> (<c>account.manage</c>). No project-module grants.
/// </para>
/// <para>
/// Contractor evaluation for the contractor role is view of the caller's own result only
/// (<see cref="AuthorizationGrant.RequiresOwnResult"/>). Register of that module is denied.
/// The stage-23 report test is out of scope; the policy is recorded here.
/// </para>
/// </remarks>
public static class AuthorizationMatrix
{
    private static readonly string[] ProjectControlRoleCodes =
    [
        WellKnownRoleCodes.ProjectControlPlanning,
        WellKnownRoleCodes.ProjectControlCost,
        WellKnownRoleCodes.ProjectControlRisk,
        WellKnownRoleCodes.ProjectControlContract,
        WellKnownRoleCodes.ProjectControlQuality,
        WellKnownRoleCodes.ProjectControlDocuments,
        WellKnownRoleCodes.ProjectControlSecurity,
    ];

    private static readonly HashSet<string> ApproveRoleCodes = new(StringComparer.Ordinal)
    {
        WellKnownRoleCodes.SteeringCommitteeMember,
        WellKnownRoleCodes.ProgramManager,
        WellKnownRoleCodes.SubprojectManager,
        WellKnownRoleCodes.Supervisor,
    };

    private static readonly AuthorizationGrant[] GrantList = Build();

    private static readonly FrozenDictionary<GrantKey, AuthorizationGrant> Lookup = Index(GrantList);

    public static IReadOnlyList<AuthorizationGrant> Grants => GrantList;

    public static bool TryGet(
        string? roleCode,
        AuthorizationResourceType resourceType,
        AuthorizationAction action,
        out AuthorizationGrant grant)
    {
        if (string.IsNullOrEmpty(roleCode))
        {
            grant = default;
            return false;
        }

        return Lookup.TryGetValue(new GrantKey(roleCode, resourceType, action), out grant);
    }

    private static AuthorizationGrant[] Build()
    {
        var grants = new List<AuthorizationGrant>(192);
        AddRequirementsMatrix(grants);
        AddAuditor(grants);
        AddMachine(grants);
        AddContractOwner(grants);
        AddBeneficiary(grants);
        AddFinancialFieldView(grants);
        EnsureConsistent(grants);
        return grants
            .OrderBy(grant => grant.RoleCode, StringComparer.Ordinal)
            .ThenBy(grant => grant.ResourceType)
            .ThenBy(grant => grant.Action)
            .ToArray();
    }

    private static void AddRequirementsMatrix(List<AuthorizationGrant> grants)
    {
        // Columns: steering | program manager | subproject manager* | expert* | supervisor | contractor* | system admin
        // §7 row 1 strategic dashboard: م | م | — | — | — | — | —
        Grant(grants, WellKnownRoleCodes.SteeringCommitteeMember, AuthorizationResourceType.StrategicDashboard, false, AuthorizationAction.View);
        Grant(grants, WellKnownRoleCodes.ProgramManager, AuthorizationResourceType.StrategicDashboard, false, AuthorizationAction.View);

        // §7 row 2 plan and progress: م | م,ت | م,ت* | م,ث* | م,ت | ث* | —
        Grant(grants, WellKnownRoleCodes.SteeringCommitteeMember, AuthorizationResourceType.PlanProgress, false, AuthorizationAction.View);
        Grant(grants, WellKnownRoleCodes.ProgramManager, AuthorizationResourceType.PlanProgress, false, AuthorizationAction.View, AuthorizationAction.Approve);
        Grant(grants, WellKnownRoleCodes.SubprojectManager, AuthorizationResourceType.PlanProgress, true, AuthorizationAction.View, AuthorizationAction.Approve);
        GrantExperts(grants, AuthorizationResourceType.PlanProgress, AuthorizationAction.View, AuthorizationAction.Register);
        Grant(grants, WellKnownRoleCodes.Supervisor, AuthorizationResourceType.PlanProgress, false, AuthorizationAction.View, AuthorizationAction.Approve);
        Grant(grants, WellKnownRoleCodes.ContractorUser, AuthorizationResourceType.PlanProgress, true, AuthorizationAction.Register);

        // §7 row 3 cost and payment: م | م,ت | م,ت* | م,ث* | م,ت | ث* | —
        Grant(grants, WellKnownRoleCodes.SteeringCommitteeMember, AuthorizationResourceType.CostPayment, false, AuthorizationAction.View);
        Grant(grants, WellKnownRoleCodes.ProgramManager, AuthorizationResourceType.CostPayment, false, AuthorizationAction.View, AuthorizationAction.Approve);
        Grant(grants, WellKnownRoleCodes.SubprojectManager, AuthorizationResourceType.CostPayment, true, AuthorizationAction.View, AuthorizationAction.Approve);
        GrantExperts(grants, AuthorizationResourceType.CostPayment, AuthorizationAction.View, AuthorizationAction.Register);
        Grant(grants, WellKnownRoleCodes.Supervisor, AuthorizationResourceType.CostPayment, false, AuthorizationAction.View, AuthorizationAction.Approve);
        Grant(grants, WellKnownRoleCodes.ContractorUser, AuthorizationResourceType.CostPayment, true, AuthorizationAction.Register);

        // §7 row 4 contract and obligations: م | م | م* | م,ث* | م | م* | —
        Grant(grants, WellKnownRoleCodes.SteeringCommitteeMember, AuthorizationResourceType.ContractObligation, false, AuthorizationAction.View);
        Grant(grants, WellKnownRoleCodes.ProgramManager, AuthorizationResourceType.ContractObligation, false, AuthorizationAction.View);
        Grant(grants, WellKnownRoleCodes.SubprojectManager, AuthorizationResourceType.ContractObligation, true, AuthorizationAction.View);
        GrantExperts(grants, AuthorizationResourceType.ContractObligation, AuthorizationAction.View, AuthorizationAction.Register);
        Grant(grants, WellKnownRoleCodes.Supervisor, AuthorizationResourceType.ContractObligation, false, AuthorizationAction.View);
        Grant(grants, WellKnownRoleCodes.ContractorUser, AuthorizationResourceType.ContractObligation, true, AuthorizationAction.View);

        // §7 row 5 risk, issue, action: م | م,ت | م,ث,ت* | م,ث* | م,ث | م,ث* | —
        Grant(grants, WellKnownRoleCodes.SteeringCommitteeMember, AuthorizationResourceType.RiskIssueAction, false, AuthorizationAction.View);
        Grant(grants, WellKnownRoleCodes.ProgramManager, AuthorizationResourceType.RiskIssueAction, false, AuthorizationAction.View, AuthorizationAction.Approve);
        Grant(grants, WellKnownRoleCodes.SubprojectManager, AuthorizationResourceType.RiskIssueAction, true, AuthorizationAction.View, AuthorizationAction.Register, AuthorizationAction.Approve);
        GrantExperts(grants, AuthorizationResourceType.RiskIssueAction, AuthorizationAction.View, AuthorizationAction.Register);
        Grant(grants, WellKnownRoleCodes.Supervisor, AuthorizationResourceType.RiskIssueAction, false, AuthorizationAction.View, AuthorizationAction.Register);
        Grant(grants, WellKnownRoleCodes.ContractorUser, AuthorizationResourceType.RiskIssueAction, true, AuthorizationAction.View, AuthorizationAction.Register);

        // §7 row 6 change request: ت | م,ت | م,ث* | م,ث* | م | ث* | —
        Grant(grants, WellKnownRoleCodes.SteeringCommitteeMember, AuthorizationResourceType.ChangeRequest, false, AuthorizationAction.Approve);
        Grant(grants, WellKnownRoleCodes.ProgramManager, AuthorizationResourceType.ChangeRequest, false, AuthorizationAction.View, AuthorizationAction.Approve);
        Grant(grants, WellKnownRoleCodes.SubprojectManager, AuthorizationResourceType.ChangeRequest, true, AuthorizationAction.View, AuthorizationAction.Register);
        GrantExperts(grants, AuthorizationResourceType.ChangeRequest, AuthorizationAction.View, AuthorizationAction.Register);
        Grant(grants, WellKnownRoleCodes.Supervisor, AuthorizationResourceType.ChangeRequest, false, AuthorizationAction.View);
        Grant(grants, WellKnownRoleCodes.ContractorUser, AuthorizationResourceType.ChangeRequest, true, AuthorizationAction.Register);

        // §7 row 7 contractor evaluation: م | م,ت | م,ث* | م,ث* | م,ث | own result | —
        Grant(grants, WellKnownRoleCodes.SteeringCommitteeMember, AuthorizationResourceType.ContractorEvaluation, false, AuthorizationAction.View);
        Grant(grants, WellKnownRoleCodes.ProgramManager, AuthorizationResourceType.ContractorEvaluation, false, AuthorizationAction.View, AuthorizationAction.Approve);
        Grant(grants, WellKnownRoleCodes.SubprojectManager, AuthorizationResourceType.ContractorEvaluation, true, AuthorizationAction.View, AuthorizationAction.Register);
        GrantExperts(grants, AuthorizationResourceType.ContractorEvaluation, AuthorizationAction.View, AuthorizationAction.Register);
        Grant(grants, WellKnownRoleCodes.Supervisor, AuthorizationResourceType.ContractorEvaluation, false, AuthorizationAction.View, AuthorizationAction.Register);
        Grant(grants, WellKnownRoleCodes.ContractorUser, AuthorizationResourceType.ContractorEvaluation, true, true, AuthorizationAction.View);

        // §7 row 8 documents: م | م | م,ث* | م,ث* | م | م,ث* | —
        Grant(grants, WellKnownRoleCodes.SteeringCommitteeMember, AuthorizationResourceType.Document, false, AuthorizationAction.View);
        Grant(grants, WellKnownRoleCodes.ProgramManager, AuthorizationResourceType.Document, false, AuthorizationAction.View);
        Grant(grants, WellKnownRoleCodes.SubprojectManager, AuthorizationResourceType.Document, true, AuthorizationAction.View, AuthorizationAction.Register);
        GrantExperts(grants, AuthorizationResourceType.Document, AuthorizationAction.View, AuthorizationAction.Register);
        Grant(grants, WellKnownRoleCodes.Supervisor, AuthorizationResourceType.Document, false, AuthorizationAction.View);
        Grant(grants, WellKnownRoleCodes.ContractorUser, AuthorizationResourceType.Document, true, AuthorizationAction.View, AuthorizationAction.Register);

        // §7 row 9 users and configuration: — | م | — | — | — | — | م,ث
        // ث on this row is register plus account.manage (the RBAC "manage users" verb).
        Grant(grants, WellKnownRoleCodes.ProgramManager, AuthorizationResourceType.UsersAndConfiguration, false, AuthorizationAction.View);
        Grant(
            grants,
            WellKnownRoleCodes.SystemAdministrator,
            AuthorizationResourceType.UsersAndConfiguration,
            false,
            AuthorizationAction.View,
            AuthorizationAction.Register,
            AuthorizationAction.ManageAccounts);

        // §7 row 10 audit log: — | م | — | — | — | — | م (technical)
        Grant(grants, WellKnownRoleCodes.ProgramManager, AuthorizationResourceType.AuditLog, false, AuthorizationAction.View);
        Grant(grants, WellKnownRoleCodes.SystemAdministrator, AuthorizationResourceType.AuditLog, false, AuthorizationAction.View);
    }

    private static void AddFinancialFieldView(List<AuthorizationGrant> grants)
    {
        // ACC-03. Experts, steering, contractor, auditor, machine, contract owner, and system administrator stay without amounts.
        Grant(
            grants,
            WellKnownRoleCodes.ProgramManager,
            AuthorizationResourceType.CostPayment,
            false,
            AuthorizationAction.ViewFinancialFields);
        Grant(
            grants,
            WellKnownRoleCodes.ProgramManager,
            AuthorizationResourceType.ContractObligation,
            false,
            AuthorizationAction.ViewFinancialFields);
        Grant(
            grants,
            WellKnownRoleCodes.SubprojectManager,
            AuthorizationResourceType.CostPayment,
            true,
            AuthorizationAction.ViewFinancialFields);
        Grant(
            grants,
            WellKnownRoleCodes.SubprojectManager,
            AuthorizationResourceType.ContractObligation,
            true,
            AuthorizationAction.ViewFinancialFields);
        Grant(
            grants,
            WellKnownRoleCodes.Supervisor,
            AuthorizationResourceType.CostPayment,
            false,
            AuthorizationAction.ViewFinancialFields);
        Grant(
            grants,
            WellKnownRoleCodes.Supervisor,
            AuthorizationResourceType.ContractObligation,
            false,
            AuthorizationAction.ViewFinancialFields);
    }

    private static void AddAuditor(List<AuthorizationGrant> grants)
    {
        // View-only on every module. The mission window is enforced by AuthorizationDecisionService.
        foreach (var resourceType in Enum.GetValues<AuthorizationResourceType>())
        {
            Grant(grants, WellKnownRoleCodes.Auditor, resourceType, false, AuthorizationAction.View);
        }
    }

    private static void AddMachine(List<AuthorizationGrant> grants)
    {
        ReadOnlySpan<AuthorizationResourceType> modules =
        [
            AuthorizationResourceType.PlanProgress,
            AuthorizationResourceType.CostPayment,
            AuthorizationResourceType.ContractObligation,
            AuthorizationResourceType.RiskIssueAction,
            AuthorizationResourceType.ChangeRequest,
            AuthorizationResourceType.Document,
        ];

        foreach (var resourceType in modules)
        {
            Grant(
                grants,
                WellKnownRoleCodes.MachineAccount,
                resourceType,
                true,
                AuthorizationAction.View,
                AuthorizationAction.Register);
        }
    }

    private static void AddContractOwner(List<AuthorizationGrant> grants)
    {
        Grant(
            grants,
            WellKnownRoleCodes.ContractOwner,
            AuthorizationResourceType.ContractObligation,
            true,
            AuthorizationAction.View,
            AuthorizationAction.Register);
        Grant(grants, WellKnownRoleCodes.ContractOwner, AuthorizationResourceType.CostPayment, true, AuthorizationAction.View);
        Grant(grants, WellKnownRoleCodes.ContractOwner, AuthorizationResourceType.ChangeRequest, true, AuthorizationAction.View);
    }

    private static void AddBeneficiary(List<AuthorizationGrant> grants)
    {
        Grant(
            grants,
            WellKnownRoleCodes.BeneficiaryRepresentative,
            AuthorizationResourceType.Document,
            true,
            AuthorizationAction.View,
            AuthorizationAction.Register);
    }

    private static void GrantExperts(
        List<AuthorizationGrant> grants,
        AuthorizationResourceType resourceType,
        params AuthorizationAction[] actions)
    {
        foreach (var roleCode in ProjectControlRoleCodes)
        {
            Grant(grants, roleCode, resourceType, true, false, actions);
        }
    }

    private static void Grant(
        List<AuthorizationGrant> grants,
        string roleCode,
        AuthorizationResourceType resourceType,
        bool requiresExplicitScope,
        params AuthorizationAction[] actions)
    {
        Grant(grants, roleCode, resourceType, requiresExplicitScope, false, actions);
    }

    private static void Grant(
        List<AuthorizationGrant> grants,
        string roleCode,
        AuthorizationResourceType resourceType,
        bool requiresExplicitScope,
        bool ownResult,
        params AuthorizationAction[] actions)
    {
        if (actions.Length == 0)
        {
            throw new InvalidOperationException($"Authorization cell '{roleCode}' / {resourceType} has no action.");
        }

        foreach (var action in actions)
        {
            if (!Enum.IsDefined(action))
            {
                throw new InvalidOperationException($"Undefined authorization action '{action}'.");
            }

            var requiresOwnResult = ownResult && action == AuthorizationAction.View;
            grants.Add(new AuthorizationGrant(roleCode, resourceType, action, requiresExplicitScope, requiresOwnResult));
        }
    }

    private static FrozenDictionary<GrantKey, AuthorizationGrant> Index(IReadOnlyList<AuthorizationGrant> grants)
    {
        var map = new Dictionary<GrantKey, AuthorizationGrant>(grants.Count);
        foreach (var grant in grants)
        {
            if (!map.TryAdd(new GrantKey(grant.RoleCode, grant.ResourceType, grant.Action), grant))
            {
                throw new InvalidOperationException(
                    $"Duplicate authorization grant '{grant.RoleCode}' / {grant.ResourceType} / {grant.Action}.");
            }
        }

        return map.ToFrozenDictionary();
    }

    private static void EnsureConsistent(List<AuthorizationGrant> grants)
    {
        var roles = RoleCatalog.Defaults.ToDictionary(role => role.Code, StringComparer.Ordinal);
        var grantedRoles = new HashSet<string>(StringComparer.Ordinal);
        var sawOwnResult = false;

        foreach (var grant in grants)
        {
            if (!roles.TryGetValue(grant.RoleCode, out var role))
            {
                throw new InvalidOperationException($"Authorization matrix references unknown role '{grant.RoleCode}'.");
            }

            if (role.RequiresExplicitScope != grant.RequiresExplicitScope)
            {
                throw new InvalidOperationException(
                    $"Scope flag for '{grant.RoleCode}' on {grant.ResourceType}/{grant.Action} does not match RoleCatalog.");
            }

            if (!Enum.IsDefined(grant.Action) || !Enum.IsDefined(grant.ResourceType))
            {
                throw new InvalidOperationException("Authorization matrix contains an undefined action or resource.");
            }

            if (grant.Action is AuthorizationAction.Export or AuthorizationAction.ExportConfidential)
            {
                throw new InvalidOperationException(
                    "record.export and record.export_confidential are not in the base matrix. Confidential export stays denied.");
            }

            if (grant.Action == AuthorizationAction.ViewFinancialFields)
            {
                if (grant.ResourceType is not (AuthorizationResourceType.CostPayment or AuthorizationResourceType.ContractObligation))
                {
                    throw new InvalidOperationException("Financial field view is only valid on cost and contract resources.");
                }

                if (grant.RoleCode is not (WellKnownRoleCodes.ProgramManager
                    or WellKnownRoleCodes.SubprojectManager
                    or WellKnownRoleCodes.Supervisor))
                {
                    throw new InvalidOperationException($"'{grant.RoleCode}' is not granted financial field view.");
                }
            }

            if (grant.RequiresOwnResult)
            {
                sawOwnResult = true;
                if (grant.RoleCode != WellKnownRoleCodes.ContractorUser
                    || grant.ResourceType != AuthorizationResourceType.ContractorEvaluation
                    || grant.Action != AuthorizationAction.View)
                {
                    throw new InvalidOperationException(
                        "Own-result is only valid for contractor view of contractor evaluation (matrix §7).");
                }
            }

            if (grant.Action == AuthorizationAction.ManageAccounts
                && (grant.RoleCode != WellKnownRoleCodes.SystemAdministrator
                    || grant.ResourceType != AuthorizationResourceType.UsersAndConfiguration))
            {
                throw new InvalidOperationException(
                    "account.manage is only granted to the system administrator on users and configuration.");
            }

            if (grant.Action == AuthorizationAction.Approve && !ApproveRoleCodes.Contains(grant.RoleCode))
            {
                throw new InvalidOperationException(
                    $"'{grant.RoleCode}' is not an approver on the base matrix ({grant.ResourceType}).");
            }

            if (grant.RoleCode == WellKnownRoleCodes.SystemAdministrator
                && grant.ResourceType is not (AuthorizationResourceType.UsersAndConfiguration or AuthorizationResourceType.AuditLog))
            {
                throw new InvalidOperationException("System administrator has no project-module grants.");
            }

            if (grant.RoleCode == WellKnownRoleCodes.Auditor && grant.Action != AuthorizationAction.View)
            {
                throw new InvalidOperationException("Auditor grants are view-only. The mission window is not a matrix cell.");
            }

            if (grant.RoleCode == WellKnownRoleCodes.MachineAccount)
            {
                if (grant.Action is not (AuthorizationAction.View or AuthorizationAction.Register))
                {
                    throw new InvalidOperationException("Machine grants are view and register only.");
                }

                if (grant.ResourceType is AuthorizationResourceType.StrategicDashboard
                    or AuthorizationResourceType.UsersAndConfiguration
                    or AuthorizationResourceType.AuditLog
                    or AuthorizationResourceType.ContractorEvaluation)
                {
                    throw new InvalidOperationException($"Machine account is denied on {grant.ResourceType}.");
                }
            }

            grantedRoles.Add(grant.RoleCode);
        }

        if (!sawOwnResult)
        {
            throw new InvalidOperationException("Contractor own-result view is required by matrix §7.");
        }

        foreach (var role in roles.Keys)
        {
            if (!grantedRoles.Contains(role))
            {
                throw new InvalidOperationException(
                    $"Authorization matrix has no grants for role '{role}'. Add an explicit cell or the role stays unreachable.");
            }
        }
    }

    private readonly record struct GrantKey(
        string RoleCode,
        AuthorizationResourceType ResourceType,
        AuthorizationAction Action);
}
