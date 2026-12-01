using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using GovCloud.Host.IntegrationTests.Authentication;
using GovCloud.Modules.Coding.Application;
using GovCloud.Modules.Coding.Contracts;
using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GovCloud.Host.IntegrationTests;

public sealed class CodingEndpointsTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Actor_uses_effective_mission_and_keeps_program_and_contract_ids_out_of_subproject_settings(bool activeMission)
    {
        using var baseFactory = new AuthenticationApiFactory();
        var clock = new SystemClock();
        var store = new HostFakeCodingStore(clock);
        using var factory = baseFactory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<ICodingStore>();
            services.AddSingleton<ICodingStore>(store);
        }));
        var program = Guid.NewGuid();
        var contract = Guid.NewGuid();
        baseFactory.Accounts.Set("scoped-auditor", LocalAccountLookup.Active(new AuthenticatedAccount(
            Guid.NewGuid(), "scoped-auditor", "ممیز", AccountKindDto.Human,
            [new(Guid.NewGuid(), Guid.NewGuid(), WellKnownRoleCodes.Auditor, false, ScopeKindDto.Program, [program], true),
             new(Guid.NewGuid(), Guid.NewGuid(), WellKnownRoleCodes.ProjectControlDocuments, true, ScopeKindDto.Contract, [contract], true)],
            AuditorMissionActive: activeMission)));
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", baseFactory.Keys.Mint("scoped-auditor"));
        using var response = await client.GetAsync("/api/v1/coding/wbs-nodes?includeInactive=false");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(store.LastSession);
        Assert.Empty(store.LastSession.AllowedSubprojects);
        Assert.Equal(activeMission, store.LastSession.IsAuditor);
        Assert.Equal(activeMission ? new[] { program } : [], store.LastSession.AllowedPrograms);
    }

    [Fact]
    public async Task Unauthenticated_coding_requests_return_401()
    {
        using var factory = new AuthenticationApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/v1/coding/wbs-levels");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task System_admin_can_create_custom_wbs_level_and_planner_is_forbidden()
    {
        using var baseFactory = new AuthenticationApiFactory();
        var clock = new FixedClock(Instant.FromUtc(new DateTime(2026, 12, 1, 13, 0, 0, DateTimeKind.Utc)));
        var store = new HostFakeCodingStore(clock);

        using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ICodingStore>();
                services.AddSingleton<ICodingStore>(store);
            });
        });

        var programId = Guid.Parse("019a0802-0000-7000-8000-000000000001");
        var subprojectId = Guid.Parse("019a0802-0000-7000-8000-000000000002");

        baseFactory.Accounts.Set(
            "kc-sysadmin",
            LocalAccountLookup.Active(
                new AuthenticatedAccount(
                    Guid.Parse("019a0802-0000-7000-8000-000000000010"),
                    "kc-sysadmin",
                    "مدیر سامانه",
                    AccountKindDto.Human,
                    [
                        new RoleAssignmentView(
                            Guid.Parse("019a0802-0000-7000-8000-000000000020"),
                            Guid.Parse("019a0802-0000-7000-8000-000000000030"),
                            WellKnownRoleCodes.SystemAdministrator,
                            RequiresExplicitScope: false,
                            ScopeKindDto.Program,
                            [programId],
                            GrantsDetailedDataAccess: true),
                    ])));

        baseFactory.Accounts.Set(
            "kc-planner",
            LocalAccountLookup.Active(
                new AuthenticatedAccount(
                    Guid.Parse("019a0802-0000-7000-8000-000000000011"),
                    "kc-planner",
                    "کارشناس برنامه‌ریزی",
                    AccountKindDto.Human,
                    [
                        new RoleAssignmentView(
                            Guid.Parse("019a0802-0000-7000-8000-000000000021"),
                            Guid.Parse("019a0802-0000-7000-8000-000000000031"),
                            WellKnownRoleCodes.ProjectControlPlanning,
                            RequiresExplicitScope: true,
                            ScopeKindDto.Subproject,
                            [subprojectId],
                            GrantsDetailedDataAccess: true),
                    ])));

        using var client = factory.CreateClient();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            baseFactory.Keys.Mint("kc-planner"));
        using var forbidden = await client.PostAsJsonAsync(
            "/api/v1/coding/wbs-levels",
            new { code = "phase", title = "فاز", allowedParentLevelIds = new[] { WbsLevelCatalog.SubprojectLevelId }, acceptsActivities = true });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            baseFactory.Keys.Mint("kc-sysadmin"));
        using var created = await client.PostAsJsonAsync(
            "/api/v1/coding/wbs-levels",
            new { code = "phase", title = "فاز اجرایی", allowedParentLevelIds = new[] { WbsLevelCatalog.SubprojectLevelId }, acceptsActivities = true });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var body = await created.Content.ReadFromJsonAsync<WbsLevelView>();
        Assert.NotNull(body);
        Assert.Equal("phase", body!.Code);
        Assert.Equal("فاز اجرایی", body.Title);
        Assert.True(body.AcceptsActivities);
    }

    [Fact]
    public async Task OpenApi_includes_coding_endpoints_with_persian_descriptions()
    {
        using var factory = new GovCloudApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();

        using var doc = JsonDocument.Parse(json);
        var paths = doc.RootElement.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/api/v1/coding/wbs-levels", out var levelsPath));
        Assert.True(levelsPath.TryGetProperty("post", out var createLevelOp));
        Assert.Contains("سطح", createLevelOp.GetProperty("summary").GetString(), StringComparison.Ordinal);
        Assert.True(paths.TryGetProperty("/api/v1/coding/wbs-nodes", out _));
    }

    private sealed class HostFakeCodingStore : ICodingStore
    {
        private readonly List<WbsLevelDefinition> _levels = [];
        public RlsSessionContext? LastSession { get; private set; }

        public HostFakeCodingStore(IClock clock)
        {
            _levels.AddRange(WbsLevelCatalog.CreateDefaults(clock, Guid.Parse("019a0802-0000-7000-8000-000000000099")).Value);
        }

        public Task<IReadOnlyList<WbsLevelDefinition>> ListLevelsAsync(
            bool includeInactive,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<WbsLevelDefinition>>(_levels.ToArray());

        public Task<WbsLevelDefinition?> FindLevelByIdAsync(Guid levelId, CancellationToken cancellationToken = default) =>
            Task.FromResult(_levels.SingleOrDefault(l => l.Id == levelId));

        public Task<Result<WbsLevelDefinition>> CommitCreateLevelAsync(
            WbsLevelDefinition level,
            Func<IReadOnlySet<Guid>, Result> validateParentLevels,
            Modules.Audit.Contracts.AuditEventDraft auditDraft,
            CancellationToken cancellationToken = default)
        {
            var check = validateParentLevels(_levels.Select(l => l.Id).ToHashSet());
            if (check.IsFailure)
            {
                return Task.FromResult(Result.Failure<WbsLevelDefinition>(check.Error));
            }

            _levels.Add(level);
            return Task.FromResult(Result.Success(level));
        }

        public Task<Result<WbsLevelDefinition>> CommitUpdateLevelAsync(
            Guid levelId,
            Func<WbsLevelDefinition, IReadOnlySet<Guid>, Result> update,
            Func<WbsLevelDefinition, Modules.Audit.Contracts.AuditEventDraft> buildAudit,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure<WbsLevelDefinition>(CodingErrors.LevelNotFound()));

        public Task<Result> CommitDeleteLevelAsync(
            Guid levelId,
            Func<WbsLevelDefinition, bool, Result> delete,
            Func<WbsLevelDefinition, Modules.Audit.Contracts.AuditEventDraft> buildAudit,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure(CodingErrors.LevelNotFound()));

        public Task<IReadOnlyList<WbsNode>> ListNodesAsync(
            RlsSessionContext rlsSession,
            Guid? subprojectId,
            Guid? parentId,
            bool includeInactive,
            CancellationToken cancellationToken = default)
        {
            LastSession = rlsSession;
            return Task.FromResult<IReadOnlyList<WbsNode>>([]);
        }

        public Task<Result<WbsNode?>> FindNodeByIdAsync(
            RlsSessionContext rlsSession,
            Guid nodeId,
            Func<WbsNode, Modules.Audit.Contracts.AuditEventDraft?> buildConfidentialViewAudit,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success<WbsNode?>(null));

        public Task<Result<WbsNode>> CommitCreateNodeAsync(
            RlsSessionContext rlsSession,
            Guid levelId,
            Guid? parentId,
            Func<WbsLevelDefinition, WbsNode?, WbsLevelDefinition?, int, int, Result<WbsNode>> buildNode,
            Func<WbsNode, Modules.Audit.Contracts.AuditEventDraft> buildAudit,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure<WbsNode>(CodingErrors.StoreUnavailable()));

        public Task<Result<WbsNode>> CommitUpdateNodeAsync(
            RlsSessionContext rlsSession,
            Guid nodeId,
            Func<WbsNode, Result> updateNode,
            Func<WbsNode, Modules.Audit.Contracts.AuditEventDraft> buildAudit,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure<WbsNode>(CodingErrors.NodeNotFound()));

        public Task<Result> CommitDeleteNodeAsync(
            RlsSessionContext rlsSession,
            Guid nodeId,
            Func<WbsNode, bool, Result> deleteNode,
            Func<WbsNode, Modules.Audit.Contracts.AuditEventDraft> buildAudit,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure(CodingErrors.NodeNotFound()));
    }
}
