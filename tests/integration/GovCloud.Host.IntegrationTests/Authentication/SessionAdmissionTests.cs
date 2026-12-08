using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace GovCloud.Host.IntegrationTests.Authentication;

public sealed class SessionAdmissionTests
{
    [Fact]
    public async Task Signed_session_must_remain_active_on_every_request_and_outage_fails_closed()
    {
        using var original = new AuthenticationApiFactory();
        var admission = new Admission();
        using var factory = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<IIdentitySessionAdmission>(admission)));
        var accountId = Guid.NewGuid();
        var subject = Guid.NewGuid().ToString("D");
        original.Accounts.Set(subject, LocalAccountLookup.Active(new(accountId, subject, "نشست", AccountKindDto.Human, [])));
        using var client = factory.CreateClient();
        var token = original.Keys.Mint(subject, extraClaims: [new Claim("sid", "session-1")]);
        Assert.Equal(HttpStatusCode.OK, await RequestAsync(client, token));
        Assert.Equal(subject, admission.Subject);
        Assert.Equal("session-1", admission.SessionId);
        admission.Active = false;
        Assert.Equal(HttpStatusCode.Unauthorized, await RequestAsync(client, token));
        admission.Throw = true;
        Assert.Equal(HttpStatusCode.Unauthorized, await RequestAsync(client, token));
    }

    [Fact]
    public async Task Missing_signed_session_id_is_rejected_before_provider_lookup()
    {
        using var original = new AuthenticationApiFactory();
        var admission = new Admission();
        using var factory = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<IIdentitySessionAdmission>(admission)));
        var subject = Guid.NewGuid().ToString("D");
        original.Accounts.Set(subject, LocalAccountLookup.Active(new(Guid.NewGuid(), subject, "نشست", AccountKindDto.Human, [])));
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, await RequestAsync(client, original.Keys.Mint(subject)));
        Assert.Null(admission.Subject);
    }

    private static async Task<HttpStatusCode> RequestAsync(HttpClient client, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/samples/current-user");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }
    private sealed class Admission : IIdentitySessionAdmission
    {
        public bool Enabled => true;
        public bool Active { get; set; } = true;
        public bool Throw { get; set; }
        public string? Subject { get; private set; }
        public string? SessionId { get; private set; }
        public Task<bool> IsActiveAsync(string subject, string? sessionId, CancellationToken cancellationToken)
        {
            Subject = subject; SessionId = sessionId;
            return Throw ? Task.FromException<bool>(new HttpRequestException("unavailable")) : Task.FromResult(Active);
        }
    }
}
