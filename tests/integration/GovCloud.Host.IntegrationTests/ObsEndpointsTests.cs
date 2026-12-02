using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using GovCloud.Host.IntegrationTests.Authentication;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Coding.Application;
using GovCloud.Modules.Coding.Contracts;
using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GovCloud.Host.IntegrationTests;

public sealed class ObsEndpointsTests
{
    [Fact]
    public async Task Organization_routes_authenticate_authorize_and_return_the_tree()
    {
        using var basis = new AuthenticationApiFactory();
        var store = new MemoryObsStore();
        using var factory = basis.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IObsStore>();
            services.AddSingleton<IObsStore>(store);
        }));
        SetAccount(basis, "admin", WellKnownRoleCodes.SystemAdministrator);
        SetAccount(basis, "planner", WellKnownRoleCodes.ProjectControlPlanning);
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/coding/obs-units")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", basis.Keys.Mint("planner"));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/coding/obs-units", new { code = "A", title = "ریشه" })).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", basis.Keys.Mint("admin"));
        using var response = await client.PostAsJsonAsync("/api/v1/coding/obs-units", new { code = "A", title = "ریشه" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var root = (await response.Content.ReadFromJsonAsync<ObsUnitView>())!;
        Assert.Equal(root, await client.GetFromJsonAsync<ObsUnitView>(response.Headers.Location));
        using var childResponse = await client.PostAsJsonAsync("/api/v1/coding/obs-units", new { code = "B", title = "فرزند", parentId = root.Id });
        Assert.Equal(HttpStatusCode.Created, childResponse.StatusCode);
        var child = (await childResponse.Content.ReadFromJsonAsync<ObsUnitView>())!;
        Assert.Equal(root.Id, child.ParentId);
        var tree = await client.GetFromJsonAsync<ObsUnitView[]>("/api/v1/coding/obs-units");
        Assert.Equal(2, tree!.Length);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/coding/obs-units/{child.Id}", new { title = "جدید", isActive = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/coding/obs-units/{child.Id}")).StatusCode);
        Assert.Equal(4, store.Audits.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Wbs_http_requests_without_responsibility_are_rejected(bool update)
    {
        using var factory = new AuthenticationApiFactory();
        SetAccount(factory, "planner", WellKnownRoleCodes.ProjectControlPlanning);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Keys.Mint("planner"));
        var body = new { businessCode = "A", title = "گره", levelId = WbsLevelCatalog.ProgramLevelId, classificationCode = "normal", weight = 1, sortOrder = 0, isActive = true };
        using var response = update
            ? await client.PutAsJsonAsync($"/api/v1/coding/wbs-nodes/{Guid.NewGuid()}", body)
            : await client.PostAsJsonAsync("/api/v1/coding/wbs-nodes", body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static void SetAccount(AuthenticationApiFactory factory, string subject, string role) =>
        factory.Accounts.Set(subject, LocalAccountLookup.Active(new AuthenticatedAccount(Guid.NewGuid(), subject, "آزمون", AccountKindDto.Human,
            [new RoleAssignmentView(Guid.NewGuid(), Guid.NewGuid(), role, role != WellKnownRoleCodes.SystemAdministrator, ScopeKindDto.Program, [Guid.NewGuid()], true)])));

    private sealed class MemoryObsStore : IObsStore
    {
        private readonly List<ObsUnit> _units = [];
        public List<AuditEventDraft> Audits { get; } = [];
        public Task<Result<IReadOnlyList<ObsUnit>>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success<IReadOnlyList<ObsUnit>>(_units.Where(unit => !unit.IsDeleted).ToArray()));

        public Task<Result<ObsUnit>> CommitAsync(Func<IReadOnlyList<ObsUnit>, Result<ObsUnit>> mutate,
            Func<ObsUnit, AuditEventDraft> buildAudit, bool add, CancellationToken cancellationToken = default)
        {
            var result = mutate(_units);
            if (result.IsSuccess)
            {
                if (add)
                {
                    _units.Add(result.Value);
                }

                Audits.Add(buildAudit(result.Value));
            }

            return Task.FromResult(result);
        }
    }
}
