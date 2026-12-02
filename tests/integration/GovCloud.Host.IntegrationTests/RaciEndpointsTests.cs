using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using GovCloud.Host.IntegrationTests.Authentication;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Coding.Application;
using GovCloud.Modules.Coding.Contracts;
using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GovCloud.Host.IntegrationTests;

public sealed class RaciEndpointsTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Routing_configuration_requires_an_authenticated_local_account(bool write)
    {
        using var harness = new Harness();
        using var response = write
            ? await harness.Client.PutAsJsonAsync(harness.Route, ValidRoles())
            : await harness.Client.GetAsync(harness.Route);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(harness.Store.Audits);
    }

    [Fact]
    public async Task Password_only_approver_token_cannot_change_routing_configuration()
    {
        using var harness = new Harness();
        harness.Authorize(WellKnownRoleCodes.Supervisor, otp: false);
        using var response = await harness.Client.PutAsJsonAsync(harness.Route, ValidRoles());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(harness.Store.Matrix);
        Assert.Empty(harness.Store.Audits);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Machine_accounts_cannot_read_or_change_human_routing(bool write)
    {
        using var harness = new Harness();
        harness.Authorize(WellKnownRoleCodes.MachineAccount, kind: AccountKindDto.Machine);
        using var response = write
            ? await harness.Client.PutAsJsonAsync(harness.Route, ValidRoles())
            : await harness.Client.GetAsync(harness.Route);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null(harness.Store.Matrix);
        Assert.Empty(harness.Store.Audits);
    }

    [Fact]
    public async Task Approver_can_store_read_and_replace_all_roles_without_changing_matrix_identity()
    {
        using var harness = new Harness();
        harness.Authorize(WellKnownRoleCodes.Supervisor);

        var missing = await harness.Client.GetFromJsonAsync<RaciMatrixView>(harness.Route);
        Assert.NotNull(missing);
        Assert.Null(missing.Id);
        Assert.Empty(missing.ResponsibleRoleCodes);
        Assert.True(missing.RequiresAccountableFallback);

        using var created = await harness.Client.PutAsJsonAsync(harness.Route, ValidRoles());
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var original = await created.Content.ReadFromJsonAsync<RaciMatrixView>();
        Assert.NotNull(original);
        Assert.NotNull(original.Id);
        Assert.Equal(harness.Store.Node.Id, original.WbsNodeId);
        Assert.Equal("progress_report", original.DecisionType);
        Assert.False(original.RequiresAccountableFallback);
        Assert.Equal([WellKnownRoleCodes.ProjectControlPlanning], original.ResponsibleRoleCodes);
        Assert.Equal([WellKnownRoleCodes.Supervisor], original.AccountableRoleCodes);
        Assert.Equal([WellKnownRoleCodes.ProjectControlQuality], original.ConsultedRoleCodes);
        Assert.Equal([WellKnownRoleCodes.SubprojectManager], original.InformedRoleCodes);

        var replacement = new RaciRoles([WellKnownRoleCodes.ProjectControlQuality], [], [], []);
        using var updated = await harness.Client.PutAsJsonAsync(harness.Route, replacement);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var current = await harness.Client.GetFromJsonAsync<RaciMatrixView>(harness.Route);
        Assert.NotNull(current);
        Assert.Equal(original.Id, current.Id);
        Assert.Equal([WellKnownRoleCodes.ProjectControlQuality], current.ResponsibleRoleCodes);
        Assert.Empty(current.AccountableRoleCodes);
        Assert.Empty(current.ConsultedRoleCodes);
        Assert.Empty(current.InformedRoleCodes);
        Assert.True(current.RequiresAccountableFallback);
        Assert.Equal(2, harness.Store.Audits.Count);
        Assert.All(harness.Store.Audits, audit => Assert.Equal(AuditActions.Change, audit.Action));
    }

    [Theory]
    [InlineData(WellKnownRoleCodes.ProjectControlPlanning, HttpStatusCode.Forbidden)]
    [InlineData(WellKnownRoleCodes.ContractorUser, HttpStatusCode.NotFound)]
    public async Task Register_permission_does_not_allow_configuring_approval_candidates(string role, HttpStatusCode status)
    {
        using var harness = new Harness();
        harness.Authorize(role);
        using var response = await harness.Client.PutAsJsonAsync(harness.Route, ValidRoles());

        Assert.Equal(status, response.StatusCode);
        Assert.Null(harness.Store.Matrix);
        Assert.Empty(harness.Store.Audits);
    }

    [Theory]
    [InlineData("unknown_role")]
    [InlineData(WellKnownRoleCodes.MachineAccount)]
    [InlineData(WellKnownRoleCodes.SystemAdministrator)]
    [InlineData(WellKnownRoleCodes.Auditor)]
    public async Task Unknown_or_non_business_candidate_roles_are_rejected(string role)
    {
        using var harness = new Harness();
        harness.Authorize(WellKnownRoleCodes.Supervisor);
        using var response = await harness.Client.PutAsJsonAsync(harness.Route,
            ValidRoles() with { AccountableRoleCodes = [role] });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(harness.Store.Matrix);
        Assert.Empty(harness.Store.Audits);
    }

    [Theory]
    [InlineData("missing_responsible")]
    [InlineData("duplicate_responsible")]
    [InlineData("multiple_accountable")]
    [InlineData("too_many_consulted")]
    [InlineData("null_role")]
    public async Task Invalid_matrix_payloads_return_persian_problem_details_without_mutation(string invalid)
    {
        using var harness = new Harness();
        harness.Authorize(WellKnownRoleCodes.Supervisor);
        var roles = invalid switch
        {
            "missing_responsible" => ValidRoles() with { ResponsibleRoleCodes = null },
            "duplicate_responsible" => ValidRoles() with
            {
                ResponsibleRoleCodes = [WellKnownRoleCodes.Supervisor, WellKnownRoleCodes.Supervisor],
            },
            "multiple_accountable" => ValidRoles() with
            {
                AccountableRoleCodes = [WellKnownRoleCodes.Supervisor, WellKnownRoleCodes.SubprojectManager],
            },
            "too_many_consulted" => ValidRoles() with
            {
                ConsultedRoleCodes = Enumerable.Range(0, 33).Select(index => $"role_{index}").ToArray(),
            },
            _ => ValidRoles() with { InformedRoleCodes = [null!] },
        };
        using var response = await harness.Client.PutAsJsonAsync(harness.Route, roles);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var detail = problem.RootElement.GetProperty("detail").GetString();
        Assert.Contains("نقش", detail, StringComparison.Ordinal);
        Assert.Null(harness.Store.Matrix);
        Assert.Empty(harness.Store.Audits);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Hidden_and_missing_nodes_have_the_same_not_found_response(bool write)
    {
        using var harness = new Harness();
        harness.Authorize(WellKnownRoleCodes.Supervisor, program: Guid.NewGuid());
        using var hidden = write
            ? await harness.Client.PutAsJsonAsync(harness.Route, ValidRoles())
            : await harness.Client.GetAsync(harness.Route);
        var missingRoute = harness.Route.Replace(harness.Store.Node.Id.ToString("D"), Guid.NewGuid().ToString("D"), StringComparison.Ordinal);
        using var missing = write
            ? await harness.Client.PutAsJsonAsync(missingRoute, ValidRoles())
            : await harness.Client.GetAsync(missingRoute);

        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var hiddenProblem = JsonDocument.Parse(await hidden.Content.ReadAsStringAsync());
        using var missingProblem = JsonDocument.Parse(await missing.Content.ReadAsStringAsync());
        Assert.Equal(hiddenProblem.RootElement.GetProperty("detail").GetString(), missingProblem.RootElement.GetProperty("detail").GetString());
        Assert.Empty(harness.Store.Audits);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Omitted_decision_type_is_reserved_for_activity_nodes(bool activity)
    {
        using var harness = new Harness(activity);
        harness.Authorize(WellKnownRoleCodes.Supervisor);
        var route = $"/api/v1/coding/wbs-nodes/{harness.Store.Node.Id:D}/raci";
        using var response = await harness.Client.PutAsJsonAsync(route, ValidRoles());

        Assert.Equal(activity ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
        if (activity)
        {
            var matrix = await response.Content.ReadFromJsonAsync<RaciMatrixView>();
            Assert.NotNull(matrix);
            Assert.Equal(string.Empty, matrix.DecisionType);
        }
        else
        {
            Assert.Null(harness.Store.Matrix);
        }
    }

    [Theory]
    [InlineData("Invalid")]
    [InlineData("../other")]
    public async Task Invalid_decision_codes_are_rejected(string decisionType)
    {
        using var harness = new Harness();
        harness.Authorize(WellKnownRoleCodes.Supervisor);
        var route = $"/api/v1/coding/wbs-nodes/{harness.Store.Node.Id:D}/raci?decisionType={Uri.EscapeDataString(decisionType)}";
        using var response = await harness.Client.PutAsJsonAsync(route, ValidRoles());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(harness.Store.Audits);
    }

    [Fact]
    public async Task Unconfigured_persistence_fails_closed()
    {
        using var factory = new AuthenticationApiFactory();
        SetAccount(factory, "approver", WellKnownRoleCodes.Supervisor, Guid.NewGuid());
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(factory, "approver"));
        using var response = await client.GetAsync($"/api/v1/coding/wbs-nodes/{Guid.NewGuid():D}/raci?decisionType=progress_report");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Openapi_describes_both_raci_operations()
    {
        using var factory = new GovCloudApiFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var path = document.RootElement.GetProperty("paths").GetProperty("/api/v1/coding/wbs-nodes/{nodeId}/raci");
        foreach (var method in new[] { "get", "put" })
        {
            var operation = path.GetProperty(method);
            Assert.Contains("مسئولیت", operation.GetProperty("summary").GetString(), StringComparison.Ordinal);
            Assert.True(operation.GetProperty("responses").TryGetProperty("200", out _));
            Assert.True(operation.GetProperty("responses").TryGetProperty("401", out _));
            Assert.True(operation.GetProperty("responses").TryGetProperty("404", out _));
        }
    }

    private static RaciRoles ValidRoles() => new(
        [WellKnownRoleCodes.ProjectControlPlanning], [WellKnownRoleCodes.Supervisor],
        [WellKnownRoleCodes.ProjectControlQuality], [WellKnownRoleCodes.SubprojectManager]);

    private static string Token(AuthenticationApiFactory factory, string subject, bool otp = true) =>
        factory.Keys.Mint(subject, extraClaims: otp
            ? [new Claim("amr", "pwd"), new Claim("amr", "otp")]
            : [new Claim("amr", "pwd")]);

    private static void SetAccount(AuthenticationApiFactory factory, string subject, string role, Guid program,
        Guid? subproject = null, AccountKindDto kind = AccountKindDto.Human)
    {
        var scoped = role is WellKnownRoleCodes.ProjectControlPlanning or WellKnownRoleCodes.ContractorUser or WellKnownRoleCodes.MachineAccount;
        factory.Accounts.Set(subject, LocalAccountLookup.Active(new AuthenticatedAccount(Guid.NewGuid(), subject, "آزمون", kind,
            [new RoleAssignmentView(Guid.NewGuid(), Guid.NewGuid(), role, scoped,
                scoped ? ScopeKindDto.Subproject : ScopeKindDto.Program, [scoped ? subproject ?? program : program], true)])));
    }

    private sealed class Harness : IDisposable
    {
        private readonly AuthenticationApiFactory _basis = new();
        private readonly WebApplicationFactory<Program> _factory;
        public MemoryRaciStore Store { get; }
        public HttpClient Client { get; }
        public string Route => $"/api/v1/coding/wbs-nodes/{Store.Node.Id:D}/raci?decisionType=progress_report";

        public Harness(bool activity = false)
        {
            Store = new MemoryRaciStore(activity);
            _factory = _basis.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<IRaciStore>();
                services.AddSingleton<IRaciStore>(Store);
                services.RemoveAll<IRaciRoleCatalog>();
                services.AddSingleton<IRaciRoleCatalog>(new TestRaciRoleCatalog());
            }));
            Client = _factory.CreateClient();
        }

        public void Authorize(string role, Guid? program = null, bool otp = true, AccountKindDto kind = AccountKindDto.Human)
        {
            const string subject = "raci-user";
            SetAccount(_basis, subject, role, program ?? Store.Node.ProgramId, Store.Node.SubprojectId, kind);
            Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(_basis, subject, otp));
        }

        public void Dispose()
        {
            Client.Dispose();
            _factory.Dispose();
            _basis.Dispose();
        }
    }

    private sealed class TestRaciRoleCatalog : IRaciRoleCatalog
    {
        public Task<IReadOnlySet<string>> GetKnownCodesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(StringComparer.Ordinal)
            {
                WellKnownRoleCodes.ProjectControlPlanning, WellKnownRoleCodes.ProjectControlQuality,
                WellKnownRoleCodes.Supervisor, WellKnownRoleCodes.SubprojectManager,
            });
    }

    private sealed class MemoryRaciStore : IRaciStore
    {
        public WbsNode Node { get; }
        public WbsLevelDefinition Level { get; }
        public RaciMatrix? Matrix { get; private set; }
        public List<AuditEventDraft> Audits { get; } = [];

        public MemoryRaciStore(bool activity)
        {
            var clock = new SystemClock();
            var actor = Guid.NewGuid();
            Level = WbsLevelDefinition.Create(clock, actor,
                activity ? WellKnownWbsLevelCodes.Activity : WellKnownWbsLevelCodes.Program,
                "سطح آزمایشی", [], false).Value;
            Node = WbsNode.Create(clock, actor, "NODE", Level, null, null,
                Guid.NewGuid(), Guid.NewGuid(), "گره آزمایشی", 1, 0, DataClassification.Normal, Guid.NewGuid()).Value;
        }

        public Task<Result<RaciMatrix?>> ExecuteAsync(
            RlsSessionContext rlsSession,
            Guid nodeId,
            string decisionType,
            Func<WbsNode, WbsLevelDefinition, RaciMatrix?, Result<RaciMatrix?>> operation,
            Func<WbsNode, RaciMatrix?, AuditEventDraft?> buildAudit,
            bool write,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (nodeId != Node.Id || (!rlsSession.AllowedPrograms.Contains(Node.ProgramId)
                && !rlsSession.AllowedSubprojects.Contains(Node.SubprojectId)))
            {
                return Task.FromResult(Result.Failure<RaciMatrix?>(CodingErrors.NodeNotFound()));
            }

            var current = Matrix?.DecisionType == decisionType ? Matrix : null;
            var result = operation(Node, Level, current);
            if (result.IsSuccess)
            {
                if (write)
                {
                    Matrix = result.Value;
                }

                var audit = buildAudit(Node, result.Value);
                if (audit is not null)
                {
                    Audits.Add(audit);
                }
            }

            return Task.FromResult(result);
        }
    }
}
