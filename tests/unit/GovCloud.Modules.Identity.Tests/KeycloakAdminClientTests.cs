using System.Net;
using System.Text;
using GovCloud.Modules.Identity.Infrastructure;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Identity.Tests;

public sealed class KeycloakAdminClientTests
{
    private const string Secret = "test-client-secret";
    private const string AccessToken = "access-token-value";
    private static readonly Guid SubjectId = Guid.Parse("019a0000-0000-7000-8000-0000000000d5");

    [Fact]
    public void Disabled_options_skip_remote_requirements()
    {
        var result = new KeycloakAdminOptionsValidator().Validate(null, new KeycloakAdminOptions
        {
            Enabled = false,
            BaseUrl = "ftp://not-used",
        });

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("http://127.0.0.1:8080")]
    [InlineData("http://127.0.0.1:8080/")]
    [InlineData("https://keycloak.internal/auth")]
    public void Enabled_accepts_absolute_http_urls(string baseUrl)
    {
        var result = new KeycloakAdminOptionsValidator().Validate(null, ValidOptions(baseUrl));

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("127.0.0.1:8080")]
    [InlineData("ftp://127.0.0.1:8080")]
    [InlineData("http://user:pass@127.0.0.1:8080")]
    [InlineData("http://127.0.0.1:8080?x=1")]
    [InlineData("http://127.0.0.1:8080#frag")]
    [InlineData("/realms/govcloud")]
    public void Enabled_rejects_unusable_base_url(string baseUrl)
    {
        var options = ValidOptions(baseUrl);
        var result = new KeycloakAdminOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains("BaseUrl", string.Join(' ', result.Failures), StringComparison.Ordinal);
    }

    [Fact]
    public void Enabled_requires_realm_client_and_secret()
    {
        Assert.True(new KeycloakAdminOptionsValidator().Validate(null, ValidOptions(realm: "")).Failed);
        Assert.True(new KeycloakAdminOptionsValidator().Validate(null, ValidOptions(clientId: "")).Failed);
        Assert.True(new KeycloakAdminOptionsValidator().Validate(null, ValidOptions(clientSecret: "")).Failed);
        Assert.True(new KeycloakAdminOptionsValidator().Validate(null, ValidOptions(clientSecret: "line\nbreak")).Failed);
    }

    [Fact]
    public async Task Disabled_revoker_reports_unavailable_and_never_fakes_completion()
    {
        var logger = new CaptureLogger<UnavailableKeycloakSessionRevoker>();
        var revoker = new UnavailableKeycloakSessionRevoker(logger);

        await Assert.ThrowsAsync<KeycloakSessionRevokeException>(() => revoker.RevokeAllSessionsAsync(SubjectId.ToString("D"), CancellationToken.None));

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Debug, entry.Level);
        Assert.Contains("pending", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SubjectId.ToString("D"), entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Admin_revoker_logs_out_existing_user_without_exposing_secrets()
    {
        var handler = new ScriptedHandler(
            _ => Json(HttpStatusCode.OK, $$"""{"access_token":"{{AccessToken}}","token_type":"Bearer","expires_in":60}"""),
            _ => Json(HttpStatusCode.OK, "{}"),
            _ => new HttpResponseMessage(HttpStatusCode.NoContent));
        var revoker = CreateRevoker(handler, ValidOptions("http://127.0.0.1:8080"));

        await revoker.RevokeAllSessionsAsync(SubjectId.ToString("D"), CancellationToken.None);

        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
        Assert.Equal(
            "http://127.0.0.1:8080/realms/govcloud/protocol/openid-connect/token",
            handler.Requests[0].Uri.AbsoluteUri);
        Assert.Null(handler.Requests[0].AuthorizationParameter);
        Assert.Contains("grant_type=client_credentials", handler.Requests[0].Body, StringComparison.Ordinal);
        Assert.Contains("client_id=govcloud-identity-admin", handler.Requests[0].Body, StringComparison.Ordinal);
        Assert.Contains($"client_secret={Secret}", handler.Requests[0].Body, StringComparison.Ordinal);

        Assert.Equal(HttpMethod.Get, handler.Requests[1].Method);
        Assert.EndsWith($"/admin/realms/govcloud/users/{SubjectId:D}", handler.Requests[1].Uri.AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal("Bearer", handler.Requests[1].AuthorizationScheme);
        Assert.Equal(AccessToken, handler.Requests[1].AuthorizationParameter);

        Assert.Equal(HttpMethod.Post, handler.Requests[2].Method);
        Assert.EndsWith($"/admin/realms/govcloud/users/{SubjectId:D}/logout", handler.Requests[2].Uri.AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal(AccessToken, handler.Requests[2].AuthorizationParameter);
    }

    [Fact]
    public async Task Missing_keycloak_user_is_success_without_logout()
    {
        var handler = new ScriptedHandler(
            _ => Json(HttpStatusCode.OK, $$"""{"access_token":"{{AccessToken}}"}"""),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var revoker = CreateRevoker(handler, ValidOptions("http://127.0.0.1:8080"));

        await revoker.RevokeAllSessionsAsync(SubjectId.ToString("D"), CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Logout_failure_does_not_include_secret_or_token()
    {
        var handler = new ScriptedHandler(
            _ => Json(HttpStatusCode.OK, $$"""{"access_token":"{{AccessToken}}","client_secret":"{{Secret}}"}"""),
            _ => Json(HttpStatusCode.OK, "{}"),
            _ => new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent(Secret, Encoding.UTF8, "text/plain"),
            });
        var revoker = CreateRevoker(handler, ValidOptions("http://127.0.0.1:8080"));

        var exception = await Assert.ThrowsAsync<KeycloakSessionRevokeException>(
            () => revoker.RevokeAllSessionsAsync(SubjectId.ToString("D"), CancellationToken.None));

        Assert.Contains("500", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(AccessToken, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Non_uuid_subject_does_not_call_keycloak()
    {
        var handler = new ScriptedHandler();
        var revoker = CreateRevoker(handler, ValidOptions("http://127.0.0.1:8080"));

        var exception = await Assert.ThrowsAsync<KeycloakSessionRevokeException>(
            () => revoker.RevokeAllSessionsAsync("kc-not-a-uuid", CancellationToken.None));

        Assert.Empty(handler.Requests);
        Assert.DoesNotContain(Secret, exception.Message, StringComparison.Ordinal);
    }

    private static KeycloakAdminSessionRevoker CreateRevoker(ScriptedHandler handler, KeycloakAdminOptions options)
    {
        var client = new HttpClient(handler, disposeHandler: true);
        return new KeycloakAdminSessionRevoker(
            client,
            Options.Create(options),
            new CaptureLogger<KeycloakAdminSessionRevoker>());
    }

    private static KeycloakAdminOptions ValidOptions(
        string baseUrl = "http://127.0.0.1:8080",
        string realm = "govcloud",
        string clientId = "govcloud-identity-admin",
        string clientSecret = Secret) =>
        new()
        {
            Enabled = true,
            BaseUrl = baseUrl,
            Realm = realm,
            ClientId = clientId,
            ClientSecret = clientSecret,
        };

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _steps;

        public ScriptedHandler(params Func<HttpRequestMessage, HttpResponseMessage>[] steps)
        {
            _steps = new Queue<Func<HttpRequestMessage, HttpResponseMessage>>(steps);
        }

        public List<RecordedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new RecordedRequest(
                request.Method,
                request.RequestUri ?? throw new InvalidOperationException("Request URI is required."),
                request.Headers.Authorization?.Scheme,
                request.Headers.Authorization?.Parameter,
                body));

            if (_steps.Count == 0)
            {
                throw new InvalidOperationException("Unexpected Keycloak request.");
            }

            return _steps.Dequeue()(request);
        }
    }

    private sealed record RecordedRequest(
        HttpMethod Method,
        Uri Uri,
        string? AuthorizationScheme,
        string? AuthorizationParameter,
        string? Body);

    private sealed class CaptureLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
