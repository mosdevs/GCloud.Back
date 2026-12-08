using System.Data.Common;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Coding.Application;
using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Coding.Tests;

public sealed class WbsServiceTests
{
    private static readonly Guid SysAdminId = Guid.Parse("019a0800-0000-7000-8000-000000000101");
    private static readonly Guid PlannerId = Guid.Parse("019a0800-0000-7000-8000-000000000102");
    private static readonly Guid ProgramId = Guid.Parse("019a0800-0000-7000-8000-000000000200");
    private static readonly Guid SubprojectA = Guid.Parse("019a0800-0000-7000-8000-000000000201");
    private static readonly Guid SubprojectB = Guid.Parse("019a0800-0000-7000-8000-000000000202");

    private readonly FixedClock _clock = new(Instant.FromUtc(new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc)));

    [Fact]
    public async Task System_admin_can_add_custom_level_and_planner_can_attach_activity_without_code_change()
    {
        var store = new InMemoryCodingStore(_clock);
        var decisions = new AuthorizationDecisionService();
        var levelService = new WbsLevelService(store, decisions, _clock);
        var nodeService = new WbsNodeService(
            store,
            decisions,
            _clock,
            Options.Create(new CodingTreeOptions { MaxTreeDepth = 6, MaxChildrenPerNode = 10 }));

        var admin = AdminActor();
        var plannerA = PlannerActor(SubprojectA, DataClassification.InternalCode);

        // Planner cannot define levels (UsersAndConfiguration.Register belongs to SystemAdmin).
        var denied = await levelService.CreateAsync(
            plannerA,
            new CreateWbsLevelCommand("phase", "فاز", [WbsLevelCatalog.SubprojectLevelId], true));
        Assert.True(denied.IsFailure);
        Assert.Equal(CodingErrors.UnauthorizedCode, denied.Error.Code);

        // Admin adds custom level from data.
        var customLevel = await levelService.CreateAsync(
            admin,
            new CreateWbsLevelCommand("phase", "فاز اجرایی", [WbsLevelCatalog.SubprojectLevelId], true));
        Assert.True(customLevel.IsSuccess, customLevel.IsFailure ? customLevel.Error.ToString() : string.Empty);

        // Seed root + subproject A node as existing structure for plannerA.
        var subprojectNode = store.SeedSubprojectNode(_clock, ProgramId, SubprojectA, "SUB-A", "زیرپروژه الف");

        var phaseNode = await nodeService.CreateAsync(
            plannerA,
            new CreateWbsNodeCommand(
                "PHS-A1",
                customLevel.Value.Id,
                subprojectNode.Id,
                ProgramId,
                SubprojectA,
                "فاز اول",
                50m,
                1,
                DataClassification.NormalCode, Guid.NewGuid()));
        Assert.True(phaseNode.IsSuccess, phaseNode.IsFailure ? phaseNode.Error.ToString() : string.Empty);

        // Activity attaches under the custom level because AcceptsActivities = true.
        var activityNode = await nodeService.CreateAsync(
            plannerA,
            new CreateWbsNodeCommand(
                "ACT-A1",
                WbsLevelCatalog.ActivityLevelId,
                phaseNode.Value.Id,
                ProgramId,
                SubprojectA,
                "فعالیت فاز اول",
                25m,
                1,
                DataClassification.InternalCode, Guid.NewGuid()));
        Assert.True(activityNode.IsSuccess, activityNode.IsFailure ? activityNode.Error.ToString() : string.Empty);
        Assert.Equal(3, store.AuditEvents.Count);
    }

    [Fact]
    public async Task Tree_depth_and_children_limits_and_delete_guards_are_enforced()
    {
        var store = new InMemoryCodingStore(_clock);
        var decisions = new AuthorizationDecisionService();
        var levelService = new WbsLevelService(store, decisions, _clock);
        var nodeService = new WbsNodeService(
            store,
            decisions,
            _clock,
            Options.Create(new CodingTreeOptions { MaxTreeDepth = 3, MaxChildrenPerNode = 1 }));

        var admin = AdminActor();
        var planner = PlannerActor(SubprojectA, DataClassification.NormalCode);
        var subprojectNode = store.SeedSubprojectNode(_clock, ProgramId, SubprojectA, "SUB-A", "زیرپروژه الف");

        var wp1 = await nodeService.CreateAsync(
            planner,
            new CreateWbsNodeCommand(
                "WP-1",
                WbsLevelCatalog.WorkPackageLevelId,
                subprojectNode.Id,
                ProgramId,
                SubprojectA,
                "بسته ۱",
                100m,
                1,
                DataClassification.NormalCode, Guid.NewGuid()));
        Assert.True(wp1.IsSuccess);

        // Sibling limit = 1 under subprojectNode.
        var wp2 = await nodeService.CreateAsync(
            planner,
            new CreateWbsNodeCommand(
                "WP-2",
                WbsLevelCatalog.WorkPackageLevelId,
                subprojectNode.Id,
                ProgramId,
                SubprojectA,
                "بسته ۲",
                100m,
                2,
                DataClassification.NormalCode, Guid.NewGuid()));
        Assert.True(wp2.IsFailure);
        Assert.Equal(CodingErrors.TreeChildrenLimitExceededCode, wp2.Error.Code);

        // Depth limit = 3 (program=1, subproject=2, wp1=3, activity=4 -> rejected).
        var deepActivity = await nodeService.CreateAsync(
            planner,
            new CreateWbsNodeCommand(
                "ACT-DEEP",
                WbsLevelCatalog.ActivityLevelId,
                wp1.Value.Id,
                ProgramId,
                SubprojectA,
                "فعالیت عمیق",
                10m,
                1,
                DataClassification.NormalCode, Guid.NewGuid()));
        Assert.True(deepActivity.IsFailure);
        Assert.Equal(CodingErrors.TreeDepthExceededCode, deepActivity.Error.Code);

        // Cannot delete node with child wp1.
        var deleteParent = await nodeService.DeleteAsync(planner, subprojectNode.Id);
        Assert.True(deleteParent.IsFailure);
        Assert.Equal(CodingErrors.NodeHasChildrenCode, deleteParent.Error.Code);

        // Cannot delete system level or level in use.
        var deleteSystem = await levelService.DeleteAsync(admin, WbsLevelCatalog.WorkPackageLevelId);
        Assert.True(deleteSystem.IsFailure);
        Assert.Equal(CodingErrors.LevelSystemProtectedCode, deleteSystem.Error.Code);
    }

    [Fact]
    public async Task Subproject_scope_and_confidential_ceiling_are_enforced_with_confidential_audit()
    {
        var store = new InMemoryCodingStore(_clock);
        var decisions = new AuthorizationDecisionService();
        var nodeService = new WbsNodeService(
            store,
            decisions,
            _clock,
            Options.Create(new CodingTreeOptions()));

        var subNodeB = store.SeedSubprojectNode(_clock, ProgramId, SubprojectB, "SUB-B", "زیرپروژه ب");
        var confidentialNode = store.SeedChildNode(
            _clock,
            WbsLevelCatalog.WorkPackageLevelId,
            subNodeB,
            "WP-CONF",
            "بسته محرمانه",
            DataClassification.Confidential);

        // Planner A cannot see Subproject B node.
        var plannerA = PlannerActor(SubprojectA, DataClassification.ConfidentialCode);
        var foreignGet = await nodeService.GetByIdAsync(plannerA, confidentialNode.Id);
        Assert.True(foreignGet.IsFailure);
        Assert.Equal(CodingErrors.NodeNotFoundCode, foreignGet.Error.Code);

        // Planner B with Normal ceiling cannot see Confidential node.
        var plannerBNormal = PlannerActor(SubprojectB, DataClassification.NormalCode);
        var hiddenByCeiling = await nodeService.GetByIdAsync(plannerBNormal, confidentialNode.Id);
        Assert.True(hiddenByCeiling.IsFailure);
        Assert.Equal(CodingErrors.NodeNotFoundCode, hiddenByCeiling.Error.Code);
        Assert.Empty(store.AuditEvents);

        // Planner B with Confidential ceiling sees node and writes ConfidentialView audit.
        var plannerBConf = PlannerActor(SubprojectB, DataClassification.ConfidentialCode);
        var visible = await nodeService.GetByIdAsync(plannerBConf, confidentialNode.Id);
        Assert.True(visible.IsSuccess);
        var audit = Assert.Single(store.AuditEvents);
        Assert.Equal(AuditActions.ConfidentialView, audit.Action);
        Assert.Equal(confidentialNode.Id, audit.EntityId);
    }

    private static CodingActorContext AdminActor()
    {
        var subject = new AuthorizationSubject(
            SysAdminId,
            AccountKindDto.Human,
            IsActive: true,
            [
                new RoleAssignmentView(
                    Guid.Parse("019a0800-0000-7000-8000-000000000301"),
                    Guid.Parse("019a0800-0000-7000-8000-000000000401"),
                    WellKnownRoleCodes.SystemAdministrator,
                    RequiresExplicitScope: false,
                    ScopeKindDto.Program,
                    [ProgramId],
                    GrantsDetailedDataAccess: true),
            ])
        { PolicyGrants = AuthorizationMatrix.Grants.Select(g => g.ToPolicyGrant()).ToArray(), MfaSatisfied = true };
        return new CodingActorContext(
            subject,
            new RlsSessionContext(SysAdminId, [], DataClassification.NormalCode),
            "127.0.0.1",
            "trace-admin");
    }

    private static CodingActorContext PlannerActor(Guid subprojectId, string ceiling)
    {
        var subject = new AuthorizationSubject(
            PlannerId,
            AccountKindDto.Human,
            IsActive: true,
            [
                new RoleAssignmentView(
                    Guid.Parse("019a0800-0000-7000-8000-000000000302"),
                    Guid.Parse("019a0800-0000-7000-8000-000000000402"),
                    WellKnownRoleCodes.ProjectControlPlanning,
                    RequiresExplicitScope: true,
                    ScopeKindDto.Subproject,
                    [subprojectId],
                    GrantsDetailedDataAccess: true),
            ])
        { PolicyGrants = AuthorizationMatrix.Grants.Select(g => g.ToPolicyGrant()).ToArray(), MfaSatisfied = true };
        return new CodingActorContext(
            subject,
            new RlsSessionContext(PlannerId, [subprojectId], ceiling),
            "127.0.0.1",
            "trace-planner");
    }

    private sealed class InMemoryCodingStore : ICodingStore
    {
        private readonly List<WbsLevelDefinition> _levels = [];
        private readonly List<WbsNode> _nodes = [];

        public List<AuditEventDraft> AuditEvents { get; } = [];

        public InMemoryCodingStore(IClock clock)
        {
            _levels.AddRange(WbsLevelCatalog.CreateDefaults(clock, SysAdminId).Value);
        }

        public WbsNode SeedSubprojectNode(IClock clock, Guid programId, Guid subprojectId, string code, string title)
        {
            var program = WbsNode.Create(
                clock,
                SysAdminId,
                "PRG-" + subprojectId.ToString("N")[..4],
                _levels.Single(l => l.Id == WbsLevelCatalog.ProgramLevelId),
                null,
                null,
                programId,
                programId,
                "برنامه",
                100m,
                1,
                DataClassification.Normal, Guid.NewGuid()).Value;
            if (_nodes.All(n => n.Id != program.Id))
            {
                _nodes.Add(program);
            }

            var sub = WbsNode.Create(
                clock,
                SysAdminId,
                code,
                _levels.Single(l => l.Id == WbsLevelCatalog.SubprojectLevelId),
                program,
                _levels.Single(l => l.Id == WbsLevelCatalog.ProgramLevelId),
                programId,
                subprojectId,
                title,
                100m,
                1,
                DataClassification.Normal, Guid.NewGuid()).Value;
            _nodes.Add(sub);
            return sub;
        }

        public WbsNode SeedChildNode(
            IClock clock,
            Guid levelId,
            WbsNode parent,
            string code,
            string title,
            DataClassification classification)
        {
            var node = WbsNode.Create(
                clock,
                SysAdminId,
                code,
                _levels.Single(l => l.Id == levelId),
                parent,
                _levels.Single(l => l.Id == parent.LevelId),
                parent.ProgramId,
                parent.SubprojectId,
                title,
                50m,
                1,
                classification, Guid.NewGuid()).Value;
            _nodes.Add(node);
            return node;
        }

        public Task<IReadOnlyList<WbsLevelDefinition>> ListLevelsAsync(
            bool includeInactive,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<WbsLevelDefinition>>(
                _levels.Where(l => !l.IsDeleted && (includeInactive || l.IsActive)).ToArray());

        public Task<WbsLevelDefinition?> FindLevelByIdAsync(Guid levelId, CancellationToken cancellationToken = default) =>
            Task.FromResult(_levels.SingleOrDefault(l => !l.IsDeleted && l.Id == levelId));

        public Task<Result<WbsLevelDefinition>> CommitCreateLevelAsync(
            WbsLevelDefinition level,
            Func<IReadOnlySet<Guid>, Result> validateParentLevels,
            AuditEventDraft auditDraft,
            CancellationToken cancellationToken = default)
        {
            var ids = _levels.Where(l => !l.IsDeleted).Select(l => l.Id).ToHashSet();
            var check = validateParentLevels(ids);
            if (check.IsFailure)
            {
                return Task.FromResult(Result.Failure<WbsLevelDefinition>(check.Error));
            }

            _levels.Add(level);
            AuditEvents.Add(auditDraft);
            return Task.FromResult(Result.Success(level));
        }

        public Task<Result<WbsLevelDefinition>> CommitUpdateLevelAsync(
            Guid levelId,
            Func<WbsLevelDefinition, IReadOnlySet<Guid>, Result> update,
            Func<WbsLevelDefinition, AuditEventDraft> buildAudit,
            CancellationToken cancellationToken = default)
        {
            var level = _levels.SingleOrDefault(l => !l.IsDeleted && l.Id == levelId);
            if (level is null)
            {
                return Task.FromResult(Result.Failure<WbsLevelDefinition>(CodingErrors.LevelNotFound()));
            }

            var ids = _levels.Where(l => !l.IsDeleted).Select(l => l.Id).ToHashSet();
            var result = update(level, ids);
            if (result.IsFailure)
            {
                return Task.FromResult(Result.Failure<WbsLevelDefinition>(result.Error));
            }

            AuditEvents.Add(buildAudit(level));
            return Task.FromResult(Result.Success(level));
        }

        public Task<Result> CommitDeleteLevelAsync(
            Guid levelId,
            Func<WbsLevelDefinition, bool, Result> delete,
            Func<WbsLevelDefinition, AuditEventDraft> buildAudit,
            CancellationToken cancellationToken = default)
        {
            var level = _levels.SingleOrDefault(l => !l.IsDeleted && l.Id == levelId);
            if (level is null)
            {
                return Task.FromResult(Result.Failure(CodingErrors.LevelNotFound()));
            }

            var inUse = _nodes.Any(n => !n.IsDeleted && n.LevelId == levelId);
            var result = delete(level, inUse);
            if (result.IsFailure)
            {
                return Task.FromResult(result);
            }

            AuditEvents.Add(buildAudit(level));
            return Task.FromResult(Result.Success());
        }

        public Task<IReadOnlyList<WbsNode>> ListNodesAsync(
            RlsSessionContext rlsSession,
            Guid? subprojectId,
            Guid? parentId,
            bool includeInactive,
            CancellationToken cancellationToken = default,
        WbsNodeQuery? queryOptions = null)
        {
            var rows = _nodes
                .Where(n => !n.IsDeleted && rlsSession.AllowedSubprojects.Contains(n.SubprojectId))
                .Where(n => !subprojectId.HasValue || n.SubprojectId == subprojectId.Value)
                .Where(n => !parentId.HasValue || n.ParentId == parentId.Value)
                .Where(n => includeInactive || n.IsActive)
                .ToArray();
            return Task.FromResult<IReadOnlyList<WbsNode>>(rows);
        }

        public Task<Result<WbsNode?>> FindNodeByIdAsync(
            RlsSessionContext rlsSession,
            Guid nodeId,
            Func<WbsNode, AuditEventDraft?> buildConfidentialViewAudit,
            CancellationToken cancellationToken = default)
        {
            var node = _nodes.SingleOrDefault(
                n => !n.IsDeleted && n.Id == nodeId && rlsSession.AllowedSubprojects.Contains(n.SubprojectId));
            if (node is null)
            {
                return Task.FromResult(Result.Success<WbsNode?>(null));
            }

            var audit = buildConfidentialViewAudit(node);
            if (audit is not null)
            {
                AuditEvents.Add(audit);
            }

            return Task.FromResult(Result.Success<WbsNode?>(node));
        }

        public Task<Result<WbsNode>> CommitCreateNodeAsync(
            RlsSessionContext rlsSession,
            Guid levelId,
            Guid? parentId,
            Func<WbsLevelDefinition, WbsNode?, WbsLevelDefinition?, int, int, Result<WbsNode>> buildNode,
            Func<WbsNode, AuditEventDraft> buildAudit,
            CancellationToken cancellationToken = default)
        {
            var level = _levels.SingleOrDefault(l => !l.IsDeleted && l.Id == levelId);
            if (level is null)
            {
                return Task.FromResult(Result.Failure<WbsNode>(CodingErrors.LevelNotFound()));
            }

            WbsNode? parent = null;
            WbsLevelDefinition? parentLevel = null;
            var depth = 0;

            if (parentId.HasValue)
            {
                parent = _nodes.SingleOrDefault(
                    n => !n.IsDeleted && n.Id == parentId.Value && rlsSession.AllowedSubprojects.Contains(n.SubprojectId));
                if (parent is null)
                {
                    return Task.FromResult(Result.Failure<WbsNode>(CodingErrors.ParentNodeNotFound()));
                }

                parentLevel = _levels.SingleOrDefault(l => !l.IsDeleted && l.Id == parent.LevelId);
                depth = 1;
                var cur = parent.ParentId;
                while (cur.HasValue)
                {
                    var ancestor = _nodes.SingleOrDefault(n => !n.IsDeleted && n.Id == cur.Value);
                    if (ancestor is null)
                    {
                        break;
                    }

                    depth++;
                    cur = ancestor.ParentId;
                }
            }

            var siblings = _nodes.Count(n => !n.IsDeleted && n.ParentId == parentId);
            var built = buildNode(level, parent, parentLevel, depth, siblings);
            if (built.IsFailure)
            {
                return Task.FromResult(built);
            }

            _nodes.Add(built.Value);
            AuditEvents.Add(buildAudit(built.Value));
            return Task.FromResult(built);
        }

        public Task<Result<WbsNode>> CommitUpdateNodeAsync(
            RlsSessionContext rlsSession,
            Guid nodeId,
            Func<WbsNode, Result> updateNode,
            Func<WbsNode, AuditEventDraft> buildAudit,
            CancellationToken cancellationToken = default)
        {
            var node = _nodes.SingleOrDefault(
                n => !n.IsDeleted && n.Id == nodeId && rlsSession.AllowedSubprojects.Contains(n.SubprojectId));
            if (node is null)
            {
                return Task.FromResult(Result.Failure<WbsNode>(CodingErrors.NodeNotFound()));
            }

            var res = updateNode(node);
            if (res.IsFailure)
            {
                return Task.FromResult(Result.Failure<WbsNode>(res.Error));
            }

            AuditEvents.Add(buildAudit(node));
            return Task.FromResult(Result.Success(node));
        }

        public Task<Result> CommitDeleteNodeAsync(
            RlsSessionContext rlsSession,
            Guid nodeId,
            Func<WbsNode, bool, Result> deleteNode,
            Func<WbsNode, AuditEventDraft> buildAudit,
            CancellationToken cancellationToken = default)
        {
            var node = _nodes.SingleOrDefault(
                n => !n.IsDeleted && n.Id == nodeId && rlsSession.AllowedSubprojects.Contains(n.SubprojectId));
            if (node is null)
            {
                return Task.FromResult(Result.Failure(CodingErrors.NodeNotFound()));
            }

            var hasChildren = _nodes.Any(n => !n.IsDeleted && n.ParentId == nodeId);
            var res = deleteNode(node, hasChildren);
            if (res.IsFailure)
            {
                return Task.FromResult(res);
            }

            AuditEvents.Add(buildAudit(node));
            return Task.FromResult(Result.Success());
        }
    }
}
