using System.Net;
using System.Text;
using System.Text.Json;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Infrastructure;
using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Identity.Tests;

public sealed class KeycloakSecurityEventTests
{
    private static readonly KeycloakSecurityEventCursor Cursor = new("govcloud", 1000, 3000, 0);
    private static readonly string EventId = "019a0000-0000-7000-8000-000000000001";

    [Theory]
    [InlineData("LOGIN_ERROR")]
    [InlineData("LOGOUT")]
    [InlineData("LOGOUT_ERROR")]
    [InlineData("USER_DISABLED_BY_TEMPORARY_LOCKOUT")]
    [InlineData("USER_DISABLED_BY_PERMANENT_LOCKOUT")]
    public void Only_safe_event_metadata_is_retained(string type)
    {
        var json = JsonSerializer.Serialize(new[] { new { id = EventId, type, time = 2000, ipAddress = "203.0.113.4", details = new { username = "private-name", password = "secret-value", token = "secret-token" } } });
        var item = Assert.Single(KeycloakAdminSecurityEventSource.Parse(json, Cursor));
        Assert.Equal(type, item.Type);
        Assert.Equal(2000, item.OccurredAt.UtcDateTimeOffset.ToUnixTimeMilliseconds());
        var retained = JsonSerializer.Serialize(item);
        Assert.DoesNotContain("private-name", retained, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", retained, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("bad-id", "LOGIN_ERROR", 2000)]
    [InlineData("019a0000-0000-7000-8000-000000000001", "UPDATE_PROFILE", 2000)]
    [InlineData("019a0000-0000-7000-8000-000000000001", "LOGIN_ERROR", 999)]
    [InlineData("019a0000-0000-7000-8000-000000000001", "LOGIN_ERROR", 3001)]
    public void Invalid_identity_type_or_out_of_window_timestamp_is_rejected(string id, string type, long time)
    {
        var json = $$"""[{"id":"{{id}}","type":"{{type}}","time":{{time}}}]""";
        Assert.Throws<InvalidOperationException>(() => KeycloakAdminSecurityEventSource.Parse(json, Cursor));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[null]")]
    [InlineData("not-json")]
    [InlineData("[{\"id\":null}]")]
    public void Malformed_payload_is_rejected(string json) =>
        Assert.Throws<InvalidOperationException>(() => KeycloakAdminSecurityEventSource.Parse(json, Cursor));

    [Fact]
    public async Task Authenticated_pull_uses_closed_ascending_window_and_rejects_redirect()
    {
        var handler = new Handler();
        using var http = new HttpClient(handler);
        var options = Options.Create(new KeycloakAdminOptions { Enabled = true, BaseUrl = "https://keycloak.test", Realm = "govcloud", ClientId = "identity-admin", ClientSecret = "secret" });
        var source = new KeycloakAdminSecurityEventSource(http, options);
        Assert.Empty(await source.ReadAsync(Cursor, CancellationToken.None));
        Assert.Contains("dateFrom=1000&dateTo=3000&first=0&max=25&direction=asc", handler.EventsUri!, StringComparison.Ordinal);
        Assert.Equal("Bearer server-token", handler.Authorization);
        handler.Redirect = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => source.ReadAsync(Cursor, CancellationToken.None));
    }

    [Fact]
    public async Task Transport_failure_does_not_advance_the_durable_checkpoint()
    {
        var inbox = new Inbox();
        var importer = new KeycloakSecurityEventImporter(new FailedSource(), inbox, new FixedClock(Instant.FromUnixTimeMilliseconds(5000)));
        await Assert.ThrowsAsync<HttpRequestException>(() => importer.ImportAsync(CancellationToken.None));
        Assert.Equal(0, inbox.Commits);
    }

    private sealed class FailedSource : IKeycloakSecurityEventSource
    {
        public Task<IReadOnlyList<KeycloakSecurityEvent>> ReadAsync(KeycloakSecurityEventCursor cursor, CancellationToken cancellationToken) =>
            Task.FromException<IReadOnlyList<KeycloakSecurityEvent>>(new HttpRequestException("unavailable"));
    }

    private sealed class Inbox : IKeycloakSecurityEventInbox
    {
        public int Commits { get; private set; }
        public Task<KeycloakSecurityEventCursor?> GetCursorAsync(Instant now, CancellationToken cancellationToken) => Task.FromResult<KeycloakSecurityEventCursor?>(Cursor);
        public Task<bool> CommitPageAsync(KeycloakSecurityEventCursor cursor, IReadOnlyList<KeycloakSecurityEvent> events, CancellationToken cancellationToken)
        {
            Commits++;
            return Task.FromResult(true);
        }
    }

    private sealed class Handler : HttpMessageHandler
    {
        public bool Redirect { get; set; }
        public string? EventsUri { get; private set; }
        public string? Authorization { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"access_token\":\"server-token\"}", Encoding.UTF8, "application/json") });
            }

            EventsUri = request.RequestUri!.Query;
            Authorization = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(Redirect ? HttpStatusCode.Found : HttpStatusCode.OK) { Content = new StringContent("[]", Encoding.UTF8, "application/json") });
        }
    }
}
