using System.Text.Json;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Money;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Tests;

public sealed class ClassificationAccessTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Guid ActorId = Guid.Parse("019a0620-0000-7000-8000-000000000061");
    private static readonly Guid ProgramA = Guid.Parse("019a0620-0000-7000-8000-0000000000a1");
    private static readonly Guid SubprojectA = Guid.Parse("019a0620-0000-7000-8000-0000000000b1");
    private static readonly Guid SubprojectB = Guid.Parse("019a0620-0000-7000-8000-0000000000b2");
    private static readonly Guid ContractA = Guid.Parse("019a0620-0000-7000-8000-0000000000c1");
    private static readonly Guid NormalId = Guid.Parse("019a0620-0000-7000-8000-000000000011");
    private static readonly Guid ConfidentialId = Guid.Parse("019a0620-0000-7000-8000-000000000033");

    private readonly FixedClock _clock = new(Instant.FromUtc(new DateTime(2026, 11, 29, 8, 0, 0, DateTimeKind.Utc)));
    private readonly AuthorizationDecisionService _decisions;
    private readonly Dictionary<string, RoleDefinition> _roles;
    private int _sequence;

    public ClassificationAccessTests()
    {
        _decisions = new AuthorizationDecisionService();
        var created = RoleCatalog.CreateDefaults(_clock, ActorId);
        Assert.True(created.IsSuccess);
        _roles = created.Value.ToDictionary(role => role.Code, StringComparer.Ordinal);
    }

    [Fact]
    public void Ordinary_user_does_not_see_a_confidential_record_in_list_or_get()
    {
        var expert = Assign(WellKnownRoleCodes.ProjectControlCost, ScopeKind.Subproject, SubprojectA);
        var rows = new[]
        {
            new FinancialReadRow(Cost(NormalId, DataClassification.Normal), Source(NormalId, DataClassification.Normal)),
            new FinancialReadRow(Cost(ConfidentialId, DataClassification.Confidential), Source(ConfidentialId, DataClassification.Confidential)),
        };

        var ordinary = DataClassification.ForSessionCeiling(null);
        var listed = FinancialFieldAccess.List(_decisions, expert, rows, ordinary);
        var only = Assert.Single(listed);
        var redacted = Assert.IsType<FinancialRecordDto>(only.Payload);
        Assert.Equal(NormalId, redacted.Id);
        AssertNoAmounts(JsonSerializer.Serialize(only.Payload, Json));

        var hidden = FinancialFieldAccess.Get(
            _decisions,
            expert,
            rows[1].Resource,
            rows[1].Source,
            ordinary);
        Assert.False(hidden.IsVisible);
        Assert.Null(hidden.Payload);

        var allowed = FinancialFieldAccess.Get(
            _decisions,
            expert,
            rows[0].Resource,
            rows[0].Source,
            DataClassification.Confidential);
        Assert.True(allowed.IsVisible);
        Assert.IsType<FinancialRecordDto>(allowed.Payload);
        Assert.False(allowed.IncludesFinancialFields);
    }

    [Fact]
    public void Caller_with_a_confidential_ceiling_and_financial_permission_sees_amounts()
    {
        var manager = Assign(WellKnownRoleCodes.ProgramManager, ScopeKind.Program, ProgramA);
        var source = Source(ConfidentialId, DataClassification.Confidential);
        var resource = Cost(ConfidentialId, DataClassification.Confidential);

        Assert.Equal(AuthorizationDecision.Allow, _decisions.Authorize(manager, AuthorizationAction.View, resource));
        Assert.Equal(AuthorizationDecision.Allow, _decisions.Authorize(manager, AuthorizationAction.ViewFinancialFields, resource));

        var read = FinancialFieldAccess.Get(
            _decisions,
            manager,
            resource,
            source,
            DataClassification.ForSessionCeiling("محرمانه"));
        var full = Assert.IsType<FinancialRecordWithAmountsDto>(read.Payload);
        Assert.Equal(111.11m, full.ContractAmount);
        Assert.Equal(222.22m, full.PaymentAmount);
        Assert.Equal(333.33m, full.GuaranteeAmount);

        var otherProgram = FinancialFieldAccess.Get(
            _decisions,
            manager,
            resource with { ProgramId = Guid.Parse("019a0620-0000-7000-8000-0000000000a9") },
            source,
            DataClassification.Confidential);
        Assert.Null(otherProgram.Payload);
    }

    [Fact]
    public void Roles_without_financial_permission_omit_amounts_even_when_they_can_view()
    {
        var steering = Assign(WellKnownRoleCodes.SteeringCommitteeMember, ScopeKind.Program, ProgramA);
        var auditor = Assign(WellKnownRoleCodes.Auditor, ScopeKind.Program, ProgramA);
        var resource = Cost(NormalId, DataClassification.Normal);
        var source = Source(NormalId, DataClassification.Normal);

        foreach (var subject in new[] { steering, auditor })
        {
            Assert.Equal(AuthorizationDecision.Allow, _decisions.Authorize(subject, AuthorizationAction.View, resource));
            Assert.Equal(AuthorizationDecision.Denied, _decisions.Authorize(subject, AuthorizationAction.ViewFinancialFields, resource));
            var read = FinancialFieldAccess.Get(_decisions, subject, resource, source, DataClassification.Normal);
            Assert.IsType<FinancialRecordDto>(read.Payload);
            AssertNoAmounts(JsonSerializer.Serialize(read.Payload, Json));
        }

        var outsider = Assign(WellKnownRoleCodes.SubprojectManager, ScopeKind.Subproject, SubprojectB);
        Assert.Null(FinancialFieldAccess.Get(_decisions, outsider, resource, source, DataClassification.Confidential).Payload);
    }

    [Fact]
    public void Confidential_export_is_denied_separately_from_generic_export()
    {
        var expert = Assign(WellKnownRoleCodes.ProjectControlCost, ScopeKind.Subproject, SubprojectA);
        var manager = Assign(WellKnownRoleCodes.ProgramManager, ScopeKind.Program, ProgramA);
        var confidential = Cost(ConfidentialId, DataClassification.Confidential);
        var normal = Cost(NormalId, DataClassification.Normal);
        var persian = confidential with { ClassificationCode = DataClassification.Confidential.PersianName };
        var internalRow = confidential with { ClassificationCode = DataClassification.InternalCode };

        Assert.Equal(AuthorizationDecision.ConfidentialExportDenied, _decisions.Authorize(expert, AuthorizationAction.Export, confidential));
        Assert.Equal(AuthorizationDecision.ConfidentialExportDenied, _decisions.Authorize(manager, AuthorizationAction.Export, confidential));
        Assert.Equal(AuthorizationDecision.ConfidentialExportDenied, _decisions.Authorize(manager, AuthorizationAction.Export, persian));
        Assert.Equal(AuthorizationDecision.ConfidentialExportDenied, _decisions.Authorize(manager, AuthorizationAction.ExportConfidential, normal));
        Assert.Equal(AuthorizationDecision.Denied, _decisions.Authorize(manager, AuthorizationAction.Export, normal));
        Assert.Equal(AuthorizationDecision.Denied, _decisions.Authorize(manager, AuthorizationAction.Export, internalRow));
        Assert.Equal(AuthorizationDecision.Denied, _decisions.Authorize(expert, AuthorizationAction.Export, normal));
        Assert.DoesNotContain(AuthorizationMatrix.Grants, grant => grant.Action == AuthorizationAction.Export);
        Assert.DoesNotContain(AuthorizationMatrix.Grants, grant => grant.Action == AuthorizationAction.ExportConfidential);
    }

    [Fact]
    public void Mislabeled_classification_is_hidden()
    {
        var manager = Assign(WellKnownRoleCodes.ProgramManager, ScopeKind.Program, ProgramA);
        var source = Source(ConfidentialId, DataClassification.Confidential);
        var mislabeled = Cost(ConfidentialId, DataClassification.Normal);

        Assert.Null(FinancialFieldAccess.Get(
            _decisions,
            manager,
            mislabeled,
            source,
            DataClassification.Confidential).Payload);
    }

    private static void AssertNoAmounts(string json)
    {
        Assert.DoesNotContain("contractAmount", json, StringComparison.Ordinal);
        Assert.DoesNotContain("paymentAmount", json, StringComparison.Ordinal);
        Assert.DoesNotContain("guaranteeAmount", json, StringComparison.Ordinal);
        Assert.DoesNotContain("111.11", json, StringComparison.Ordinal);
        Assert.DoesNotContain("222.22", json, StringComparison.Ordinal);
        Assert.DoesNotContain("333.33", json, StringComparison.Ordinal);
        foreach (var name in SensitiveFinancialFields.Names)
        {
            Assert.DoesNotContain(name, json, StringComparison.Ordinal);
        }
    }

    private AuthorizationResource Cost(Guid id, DataClassification classification) =>
        new(
            AuthorizationResourceType.CostPayment,
            id,
            ProgramA,
            SubprojectA,
            ContractA,
            ClassificationCode: classification.Code);

    private static FinancialRecordSource Source(Guid id, DataClassification classification) =>
        new(
            id,
            "قرارداد نمونه",
            classification,
            new FinancialAmounts(Money.FromRials(111.11m), Money.FromRials(222.22m), Money.FromRials(333.33m)));

    private AuthorizationSubject Assign(string roleCode, ScopeKind scopeKind, params Guid[] scopeIds)
    {
        _sequence++;
        var code = $"class-{_sequence:0000}";
        var registered = UserAccount.Register(_clock, ActorId, code, "kc-" + code, "کاربر آزمون", AccountKind.Human);
        Assert.True(registered.IsSuccess);
        var assigned = registered.Value.AssignRole(_clock, ActorId, _roles[roleCode], scopeKind, scopeIds);
        Assert.True(assigned.IsSuccess);
        var subject = AuthorizationSubject.FromAccount(UserAccountMapper.ToAuthenticatedAccount(registered.Value)) with
        {
            PolicyGrants = AuthorizationMatrix.Grants.Select(g => g.ToPolicyGrant()).ToArray(),
        };
        if (string.Equals(roleCode, WellKnownRoleCodes.Auditor, StringComparison.Ordinal))
        {
            // Amount omission is separate from the mission window. This auditor is inside the window.
            subject = subject with { AuditorMissionActive = true };
        }

        return subject;
    }
}
