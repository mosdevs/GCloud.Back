using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using GovCloud.Host.IntegrationTests.Authentication;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using Microsoft.Extensions.DependencyInjection;

namespace GovCloud.Host.IntegrationTests;

public sealed class IdentityPolicyEndpointsTests
{
    [Fact]
    public async Task Routes_require_authentication_and_pass_trusted_local_policy_and_mfa_to_service()
    {
        using var baseFactory = new AuthenticationApiFactory();
        var service = new CapturingPolicyService();
        using var factory = baseFactory.WithWebHostBuilder(builder => builder.ConfigureServices(services => services.AddSingleton<IIdentityPolicyService>(service)));
        using var client = factory.CreateClient();
        var program = Guid.NewGuid();
        using var anonymous = await client.GetAsync($"/api/v1/identity/programs/{program}/roles/");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Null(service.LastSubject);
        baseFactory.Accounts.Set("policy-admin", LocalAccountLookup.Active(new AuthenticatedAccount(Guid.NewGuid(), "policy-admin", "مدیر",
            AccountKindDto.Human, [new(Guid.NewGuid(), Guid.NewGuid(), WellKnownRoleCodes.SystemAdministrator, false, ScopeKindDto.Program, [program], true)])));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", baseFactory.Keys.Mint("policy-admin"));
        using var noMfa = await client.GetAsync($"/api/v1/identity/programs/{program}/roles/");
        Assert.Equal(HttpStatusCode.Forbidden, noMfa.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", baseFactory.Keys.Mint("policy-admin",
            extraClaims: [new Claim("amr", "pwd"), new Claim("amr", "otp")]));
        using var success = await client.GetAsync($"/api/v1/identity/programs/{program}/roles/");
        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
        Assert.NotNull(service.LastSubject!.PolicyGrants);
        Assert.True(service.LastSubject.MfaSatisfied);
        using var unrelated = await client.GetAsync($"/api/v1/identity/programs/{Guid.NewGuid()}/roles/");
        Assert.Equal(HttpStatusCode.Forbidden, unrelated.StatusCode);
    }

    private sealed class CapturingPolicyService : IIdentityPolicyService
    {
        public AuthorizationSubject? LastSubject { get; private set; }
        public Task<Result<IReadOnlyList<ManagedRoleView>>> ListAsync(AuthorizationSubject? actor, Guid programId, CancellationToken cancellationToken)
        {
            LastSubject = actor;
            return Task.FromResult(IdentityAdministration.IsAdministrator(actor, programId)
                ? Result.Success<IReadOnlyList<ManagedRoleView>>([])
                : Result.Failure<IReadOnlyList<ManagedRoleView>>(new Error("identity.administration_forbidden", "مجاز نیست.")));
        }
        public Task<Result<ManagedRoleView>> CreateAsync(AuthorizationSubject? actor, Guid programId, ManagedRoleInput input, string traceId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<ManagedRoleView>> UpdateAsync(AuthorizationSubject? actor, Guid programId, Guid roleId, ManagedRoleUpdate input, string traceId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result> AssignAsync(AuthorizationSubject? actor, Guid programId, Guid userId, ManagedAssignmentInput input, string traceId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result> RevokeAsync(AuthorizationSubject? actor, Guid programId, Guid userId, Guid assignmentId, bool temporary, string traceId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
