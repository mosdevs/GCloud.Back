using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Coding.Application;
using GovCloud.Modules.Coding.Contracts;
using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Coding.Tests;

public sealed class RaciServiceTests
{
    private static readonly Guid ProgramId = Guid.NewGuid();
    private static readonly Guid SubprojectId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private readonly FixedClock _clock = new(Instant.FromUtc(new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc)));

    [Fact]
    public async Task Stored_roles_round_trip_and_replacement_changes_candidates_without_changing_matrix_id()
    {
        var store = Store();
        var service = Service(store);
        var actor = Actor();
        var created = await service.PutAsync(actor, store.Node.Id, "", Roles());
        Assert.True(created.IsSuccess);
        Assert.NotNull(created.Value.Id);
        Assert.False(created.Value.RequiresAccountableFallback);
        Assert.Equal([WellKnownRoleCodes.SubprojectManager], created.Value.AccountableRoleCodes);
        var read = await service.GetAsync(actor, store.Node.Id, "");
        Assert.Equal(created.Value.Id, read.Value.Id);
        Assert.Equal(created.Value.ResponsibleRoleCodes, read.Value.ResponsibleRoleCodes);
        var replacement = await service.PutAsync(actor, store.Node.Id, "", Roles() with { AccountableRoleCodes = [WellKnownRoleCodes.Supervisor] });
        Assert.Equal(created.Value.Id, replacement.Value.Id);
        Assert.Equal([WellKnownRoleCodes.Supervisor], replacement.Value.AccountableRoleCodes);
        Assert.Equal(2, store.Audits.Count);
        var change = Assert.Single(store.Audits[1].Changes, field => field.Name == "accountable_roles");
        Assert.Equal(WellKnownRoleCodes.SubprojectManager, change.Before);
        Assert.Equal(WellKnownRoleCodes.Supervisor, change.After);
    }

    [Fact]
    public async Task Missing_matrix_and_missing_accountable_explicitly_require_fixed_workflow_role_fallback()
    {
        var store = Store();
        var service = Service(store);
        var absent = await service.GetAsync(Actor(), store.Node.Id, "");
        Assert.True(absent.IsSuccess);
        Assert.Null(absent.Value.Id);
        Assert.True(absent.Value.RequiresAccountableFallback);
        Assert.Empty(absent.Value.ResponsibleRoleCodes);
        Assert.Null(store.Matrix);
        var written = await service.PutAsync(Actor(), store.Node.Id, "", Roles() with { AccountableRoleCodes = [] });
        Assert.True(written.IsSuccess);
        Assert.True(written.Value.RequiresAccountableFallback);
        Assert.Empty(written.Value.AccountableRoleCodes);
    }

    [Fact]
    public async Task Activity_matrix_requires_activity_level_but_decision_matrix_can_attach_to_other_levels()
    {
        var store = Store(activity: false);
        var service = Service(store);
        Assert.Equal("coding.raci_activity_required", (await service.GetAsync(Actor(), store.Node.Id, "")).Error.Code);
        Assert.Equal("coding.raci_activity_required", (await service.PutAsync(Actor(), store.Node.Id, "", Roles())).Error.Code);
        Assert.True((await service.PutAsync(Actor(), store.Node.Id, " acceptance.final ", Roles())).IsSuccess);
        Assert.True((await service.GetAsync(Actor(), store.Node.Id, "acceptance.final")).IsSuccess);
        Assert.Equal("acceptance.final", store.Matrix?.DecisionType);
    }

    [Theory]
    [InlineData(WellKnownRoleCodes.ProjectControlPlanning, CodingErrors.UnauthorizedCode)]
    [InlineData(WellKnownRoleCodes.ContractorUser, CodingErrors.NodeNotFoundCode)]
    [InlineData(WellKnownRoleCodes.SystemAdministrator, CodingErrors.NodeNotFoundCode)]
    public async Task Registration_or_configuration_privileges_do_not_allow_changing_approval_routing(string role, string expectedCode)
    {
        var store = Store();
        var result = await Service(store).PutAsync(Actor(role), store.Node.Id, "", Roles());
        Assert.Equal(expectedCode, result.Error.Code);
        Assert.Null(store.Matrix);
        Assert.Empty(store.Audits);
    }

    [Fact]
    public async Task Caller_without_view_permission_cannot_distinguish_existing_and_missing_nodes_when_writing()
    {
        var store = Store();
        var service = Service(store);
        var actor = Actor(WellKnownRoleCodes.ContractorUser);
        var existing = await service.PutAsync(actor, store.Node.Id, "", Roles());
        var missing = await service.PutAsync(actor, Guid.NewGuid(), "", Roles());
        Assert.Equal(CodingErrors.NodeNotFoundCode, existing.Error.Code);
        Assert.Equal(existing.Error, missing.Error);
        Assert.Null(store.Matrix);
        Assert.Empty(store.Audits);
    }

    [Theory]
    [InlineData(false, AccountKindDto.Human)]
    [InlineData(true, AccountKindDto.Machine)]
    public async Task Disabled_and_machine_accounts_cannot_read_or_write_routing(bool active, AccountKindDto kind)
    {
        var store = Store();
        var actor = Actor() with { Subject = Actor().Subject with { IsActive = active, Kind = kind } };
        var service = Service(store);
        Assert.Equal(CodingErrors.UnauthorizedCode, (await service.GetAsync(actor, store.Node.Id, "")).Error.Code);
        Assert.Equal(CodingErrors.UnauthorizedCode, (await service.PutAsync(actor, store.Node.Id, "", Roles())).Error.Code);
        Assert.Equal(0, store.Calls);
    }

    [Fact]
    public async Task Scope_classification_and_principal_mismatch_fail_without_disclosing_roles()
    {
        var store = Store(classification: DataClassification.Confidential);
        var service = Service(store);
        var normal = Actor(ceiling: DataClassification.NormalCode);
        Assert.Equal(CodingErrors.NodeNotFoundCode, (await service.GetAsync(normal, store.Node.Id, "")).Error.Code);
        var foreign = Actor(scope: Guid.NewGuid());
        Assert.Equal(CodingErrors.NodeNotFoundCode, (await service.GetAsync(foreign, store.Node.Id, "")).Error.Code);
        Assert.True((await service.PutAsync(foreign, store.Node.Id, "", Roles())).IsFailure);
        var mismatch = Actor() with { RlsSession = new RlsSessionContext(Guid.NewGuid(), [SubprojectId], "confidential") };
        Assert.Equal(CodingErrors.UnauthorizedCode, (await service.GetAsync(mismatch, store.Node.Id, "")).Error.Code);
        Assert.Equal(CodingErrors.NodeNotFoundCode, (await service.GetAsync(Actor(), Guid.NewGuid(), "")).Error.Code);
        Assert.Empty(store.Audits);
    }

    [Fact]
    public async Task Confidential_reads_even_when_empty_are_audited_and_role_changes_are_redacted()
    {
        var store = Store(classification: DataClassification.Confidential);
        var service = Service(store);
        Assert.True((await service.GetAsync(Actor(), store.Node.Id, "")).IsSuccess);
        Assert.Equal(AuditActions.ConfidentialView, Assert.Single(store.Audits).Action);
        Assert.True((await service.PutAsync(Actor(), store.Node.Id, "", Roles())).IsSuccess);
        var changed = store.Audits[1];
        Assert.Equal(AuditActions.Change, changed.Action);
        Assert.All(changed.Changes, field =>
        {
            Assert.Equal(AuditChangeKind.Confidential, field.Kind);
            Assert.Null(field.Before);
            Assert.Null(field.After);
        });
    }

    [Fact]
    public async Task Unknown_roles_and_inactive_nodes_are_rejected_without_persisting_matrix()
    {
        var store = Store();
        var service = Service(store);
        Assert.Equal("coding.raci_role_unknown", (await service.PutAsync(Actor(), store.Node.Id, "",
            Roles() with { ConsultedRoleCodes = ["invented_role"] })).Error.Code);
        Assert.Null(store.Matrix);
        Assert.True(store.Node.Deactivate().IsSuccess);
        Assert.Equal("coding.raci_node_inactive", (await service.PutAsync(Actor(), store.Node.Id, "", Roles())).Error.Code);
        Assert.Null(store.Matrix);
        Assert.Empty(store.Audits);
    }

    [Fact]
    public async Task Store_failure_is_preserved_and_unconfigured_store_fails_closed()
    {
        var store = Store();
        store.Failure = CodingErrors.StoreUnavailable();
        Assert.Equal(CodingErrors.StoreUnavailableCode, (await Service(store).GetAsync(Actor(), store.Node.Id, "")).Error.Code);
        var unconfigured = new RaciService(new UnconfiguredRaciStore(), new AuthorizationDecisionService(), new RoleCatalog(), _clock);
        Assert.Equal(CodingErrors.StoreUnavailableCode, (await unconfigured.PutAsync(Actor(), store.Node.Id, "", Roles())).Error.Code);
    }

    [Fact]
    public async Task Workflow_contract_reuses_authorized_read_and_exposes_replacement_and_fallback()
    {
        var store = Store();
        var service = Service(store);
        IRaciCandidateQuery query = service;
        var actor = Actor();
        var context = new RaciQueryContext(actor.Subject, actor.RlsSession, actor.ClientIp, actor.TraceId);
        var absent = await query.GetCandidatesAsync(context, store.Node.Id, "");
        Assert.True(absent.Value.RequiresAccountableFallback);
        Assert.Null(absent.Value.Id);
        Assert.True((await service.PutAsync(actor, store.Node.Id, "", Roles())).IsSuccess);
        var candidates = await query.GetCandidatesAsync(context, store.Node.Id, "");
        Assert.False(candidates.Value.RequiresAccountableFallback);
        Assert.Equal([WellKnownRoleCodes.SubprojectManager], candidates.Value.AccountableRoleCodes);
        var foreign = Actor(scope: Guid.NewGuid());
        var denied = await query.GetCandidatesAsync(
            new RaciQueryContext(foreign.Subject, foreign.RlsSession, null, null), store.Node.Id, "");
        Assert.Equal(CodingErrors.NodeNotFoundCode, denied.Error.Code);
    }

    private RaciService Service(IRaciStore store) => new(store, new AuthorizationDecisionService(), new RoleCatalog(), _clock);

    private MemoryStore Store(bool activity = true, DataClassification? classification = null)
    {
        var level = WbsLevelDefinition.Create(_clock, UserId, activity ? "activity" : "program", "سطح", [], false).Value;
        var node = WbsNode.Create(_clock, UserId, Guid.NewGuid().ToString("N"), level, null, null,
            ProgramId, SubprojectId, "گره", 1, 0, classification ?? DataClassification.Normal, Guid.NewGuid()).Value;
        return new MemoryStore(node, level);
    }

    private static CodingActorContext Actor(
        string role = WellKnownRoleCodes.SubprojectManager,
        string ceiling = DataClassification.ConfidentialCode,
        Guid? scope = null)
    {
        var id = scope ?? SubprojectId;
        var scoped = role is WellKnownRoleCodes.SubprojectManager or WellKnownRoleCodes.ProjectControlPlanning
            or WellKnownRoleCodes.ContractorUser or WellKnownRoleCodes.MachineAccount;
        var subject = new AuthorizationSubject(UserId, AccountKindDto.Human, true,
            [new RoleAssignmentView(Guid.NewGuid(), Guid.NewGuid(), role, scoped,
                scoped ? ScopeKindDto.Subproject : ScopeKindDto.Program, [scoped ? id : ProgramId], true)])
        { PolicyGrants = AuthorizationMatrix.Grants.Select(g => g.ToPolicyGrant()).ToArray(), MfaSatisfied = true };
        return new CodingActorContext(subject, new RlsSessionContext(UserId, scoped ? [id] : [], ceiling,
            allowedPrograms: scoped ? [] : [ProgramId]), "127.0.0.1", "trace-raci");
    }

    private static RaciRoles Roles() => new([WellKnownRoleCodes.ProjectControlPlanning], [WellKnownRoleCodes.SubprojectManager], [], []);

    private sealed class FixedClock(Instant now) : IClock
    {
        public Instant UtcNow => now;
    }

    private sealed class RoleCatalog : IRaciRoleCatalog
    {
        public Task<IReadOnlySet<string>> GetKnownCodesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(StringComparer.Ordinal)
            {
                WellKnownRoleCodes.ProjectControlPlanning, WellKnownRoleCodes.SubprojectManager,
                WellKnownRoleCodes.Supervisor, WellKnownRoleCodes.ProgramManager,
            });
    }

    private sealed class MemoryStore(WbsNode node, WbsLevelDefinition level) : IRaciStore
    {
        public WbsNode Node => node;
        public RaciMatrix? Matrix { get; private set; }
        public List<AuditEventDraft> Audits { get; } = [];
        public Error? Failure { get; set; }
        public int Calls { get; private set; }

        public Task<Result<RaciMatrix?>> ExecuteAsync(
            RlsSessionContext rlsSession,
            Guid nodeId,
            string decisionType,
            Func<WbsNode, WbsLevelDefinition, RaciMatrix?, Result<RaciMatrix?>> operation,
            Func<WbsNode, RaciMatrix?, AuditEventDraft?> buildAudit,
            bool write,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            if (Failure is Error failure)
            {
                return Task.FromResult(Result.Failure<RaciMatrix?>(failure));
            }

            if (nodeId != node.Id)
            {
                return Task.FromResult(Result.Failure<RaciMatrix?>(CodingErrors.NodeNotFound()));
            }

            var current = Matrix?.DecisionType == decisionType ? Matrix : null;
            var result = operation(node, level, current);
            if (result.IsSuccess)
            {
                if (write)
                {
                    Matrix = result.Value;
                }

                if (buildAudit(node, result.Value) is { } audit)
                {
                    Audits.Add(audit);
                }
            }

            return Task.FromResult(result);
        }
    }
}
