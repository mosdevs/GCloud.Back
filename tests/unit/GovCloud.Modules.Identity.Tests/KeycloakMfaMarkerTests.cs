using System.Net;
using System.Text;
using System.Text.Json;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Domain;
using GovCloud.Modules.Identity.Infrastructure;
using GovCloud.SharedKernel.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Identity.Tests;

public sealed class KeycloakMfaMarkerTests
{
    private const string Secret = "test-client-secret";
    private const string AccessToken = "access-token-value";
    private const string OtpMaterial = "otp-credential-material";
    private const string CredentialBodyMarker = "credential-body-marker";
    private static readonly Guid SubjectId = Guid.Parse("019a0000-0000-7000-8000-0000000000d6");

    [Fact]
    public void Attribute_edit_sets_required_and_preserves_other_attributes()
    {
        var updated = KeycloakMfaAttribute.WithRequirement(
            UserJson(id: "u", username: "contractor", attributes: LocaleAttributes()),
            mfaRequired: true,
            hasOtpCredential: false);

        Assert.NotNull(updated);
        using var document = JsonDocument.Parse(updated);
        var attributes = document.RootElement.GetProperty("attributes");
        Assert.Equal("fa", attributes.GetProperty("locale")[0].GetString());
        Assert.Equal(KeycloakMfaAttribute.RequiredValue, attributes.GetProperty(KeycloakMfaAttribute.Name)[0].GetString());
        Assert.Equal("contractor", document.RootElement.GetProperty("username").GetString());
        Assert.Equal("CONFIGURE_TOTP", KeycloakMfaAttribute.ConfigureTotpAction);
        AssertActionCount(document.RootElement, "CONFIGURE_TOTP", 1);
    }

    [Fact]
    public void Attribute_edit_removes_the_marker_and_rejects_a_non_object()
    {
        var cleared = KeycloakMfaAttribute.WithRequirement(
            UserJson(
                attributes: AttributesWithMfaMarker(),
                requiredActions: JsonStringArray("CONFIGURE_TOTP", "UPDATE_PASSWORD")),
            mfaRequired: false,
            hasOtpCredential: true);

        Assert.NotNull(cleared);
        using var document = JsonDocument.Parse(cleared);
        var attributes = document.RootElement.GetProperty("attributes");
        Assert.False(attributes.TryGetProperty(KeycloakMfaAttribute.Name, out _));
        Assert.Equal("fa", attributes.GetProperty("locale")[0].GetString());
        AssertActionCount(document.RootElement, "CONFIGURE_TOTP", 0);
        AssertActionCount(document.RootElement, "UPDATE_PASSWORD", 1);
        Assert.Null(KeycloakMfaAttribute.WithRequirement("[]", mfaRequired: true, hasOtpCredential: false));
        Assert.Null(KeycloakMfaAttribute.WithRequirement("{", mfaRequired: true, hasOtpCredential: false));
        Assert.Null(KeycloakMfaAttribute.WithRequirement(
            "{\"attributes\":{},\"requiredActions\":[1]}",
            mfaRequired: true,
            hasOtpCredential: false));
    }

    [Fact]
    public void Attribute_edit_drops_access_and_credentials_before_writeback()
    {
        var updated = KeycloakMfaAttribute.WithRequirement(
            UserJson(
                id: "u",
                username: "contractor",
                attributes: LocaleAttributes(),
                includeAccess: true,
                credentials: OtpCredentialList(OtpMaterial)),
            mfaRequired: true,
            hasOtpCredential: false);

        Assert.NotNull(updated);
        Assert.DoesNotContain(OtpMaterial, updated, StringComparison.Ordinal);
        Assert.DoesNotContain("manageGroupMembership", updated, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(updated);
        Assert.False(document.RootElement.TryGetProperty("access", out _));
        Assert.False(document.RootElement.TryGetProperty("credentials", out _));
        AssertActionCount(document.RootElement, "CONFIGURE_TOTP", 1);
    }

    [Fact]
    public void Credential_document_detects_otp_and_rejects_an_unreadable_payload()
    {
        Assert.Equal("otp", KeycloakMfaAttribute.OtpCredentialType);
        Assert.False(KeycloakMfaAttribute.HasOtpCredential(CredentialsJson("password")));
        Assert.False(KeycloakMfaAttribute.HasOtpCredential(CredentialsJson("OTP")));
        Assert.False(KeycloakMfaAttribute.HasOtpCredential("[]"));
        Assert.True(KeycloakMfaAttribute.HasOtpCredential(CredentialsJson("password", "otp")));
        Assert.Null(KeycloakMfaAttribute.HasOtpCredential("{"));
        Assert.Null(KeycloakMfaAttribute.HasOtpCredential("{\"type\":\"otp\"}"));
        Assert.Null(KeycloakMfaAttribute.HasOtpCredential("[null]"));
        Assert.Null(KeycloakMfaAttribute.HasOtpCredential("[{\"type\":1}]"));
    }

    [Fact]
    public async Task Disabled_marker_allows_clear_and_refuses_require_without_http_or_subject_in_logs()
    {
        var logger = new CaptureLogger<DisabledKeycloakMfaMarker>();
        var marker = new DisabledKeycloakMfaMarker(logger);

        var cleared = await marker.SyncAsync(Secret, mfaRequired: false, CancellationToken.None);
        var required = await marker.SyncAsync(SubjectId.ToString("D"), mfaRequired: true, CancellationToken.None);

        Assert.True(cleared.IsSuccess);
        Assert.Equal(IdentityErrors.MfaMarkerUnavailableCode, required.Error.Code);
        var text = string.Join('\n', logger.Entries.Select(entry => entry.Message));
        Assert.DoesNotContain(Secret, text, StringComparison.Ordinal);
        Assert.DoesNotContain(SubjectId.ToString("D"), text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Admin_marker_puts_required_attribute_without_logging_secret_or_token()
    {
        var userId = SubjectId.ToString("D");
        var handler = new ScriptedHandler(
            _ => Json(HttpStatusCode.OK, TokenJson()),
            _ => Json(HttpStatusCode.OK, UserJson(userId, "contractor", LocaleAttributes())),
            _ => Json(HttpStatusCode.OK, CredentialsJson("password")),
            _ => new HttpResponseMessage(HttpStatusCode.NoContent));
        var logger = new CaptureLogger<KeycloakAdminMfaMarker>();
        var marker = CreateMarker(handler, ValidOptions(), logger);

        var result = await marker.SyncAsync(userId, mfaRequired: true, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(4, handler.Requests.Count);
        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
        Assert.EndsWith("/realms/govcloud/protocol/openid-connect/token", handler.Requests[0].Uri.AbsoluteUri, StringComparison.Ordinal);
        Assert.Contains($"client_secret={Secret}", handler.Requests[0].Body, StringComparison.Ordinal);
        Assert.Equal(HttpMethod.Get, handler.Requests[1].Method);
        Assert.EndsWith($"/admin/realms/govcloud/users/{userId}", handler.Requests[1].Uri.AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal(AccessToken, handler.Requests[1].AuthorizationParameter);
        Assert.Equal(HttpMethod.Get, handler.Requests[2].Method);
        Assert.EndsWith($"/admin/realms/govcloud/users/{userId}/credentials", handler.Requests[2].Uri.AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal(AccessToken, handler.Requests[2].AuthorizationParameter);
        Assert.Equal(HttpMethod.Put, handler.Requests[3].Method);
        Assert.Equal(AccessToken, handler.Requests[3].AuthorizationParameter);
        var writtenBody = handler.Requests[3].Body;
        Assert.NotNull(writtenBody);
        Assert.DoesNotContain(Secret, writtenBody, StringComparison.Ordinal);
        Assert.DoesNotContain(AccessToken, writtenBody, StringComparison.Ordinal);
        using var written = JsonDocument.Parse(writtenBody);
        Assert.Equal(
            KeycloakMfaAttribute.RequiredValue,
            written.RootElement.GetProperty("attributes").GetProperty(KeycloakMfaAttribute.Name)[0].GetString());
        Assert.Equal("fa", written.RootElement.GetProperty("attributes").GetProperty("locale")[0].GetString());
        AssertActionCount(written.RootElement, "CONFIGURE_TOTP", 1);
        var logged = string.Join('\n', logger.Entries.Select(entry => entry.Message));
        Assert.Contains("mfa-required", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("mfa-cleared", logged, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, logged, StringComparison.Ordinal);
        Assert.DoesNotContain(AccessToken, logged, StringComparison.Ordinal);
        Assert.DoesNotContain(userId, logged, StringComparison.Ordinal);
        Assert.DoesNotContain(writtenBody, logged, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Put_body_omits_access_and_does_not_send_credentials_back()
    {
        var userId = SubjectId.ToString("D");
        var userJson = UserJson(
            userId,
            "contractor",
            LocaleAttributes(),
            includeAccess: true,
            credentials: OtpCredentialList(OtpMaterial));
        var (handler, marker, _) = CreateAdminMarker(
            userJson,
            _ => Json(HttpStatusCode.OK, CredentialsJson()));

        var result = await marker.SyncAsync(userId, mfaRequired: true, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var writtenBody = PutBody(handler);
        Assert.DoesNotContain(OtpMaterial, writtenBody, StringComparison.Ordinal);
        Assert.DoesNotContain("manageGroupMembership", writtenBody, StringComparison.Ordinal);
        using var written = JsonDocument.Parse(writtenBody);
        Assert.False(written.RootElement.TryGetProperty("access", out _));
        Assert.False(written.RootElement.TryGetProperty("credentials", out _));
        Assert.Equal("contractor", written.RootElement.GetProperty("username").GetString());
    }

    [Fact]
    public async Task Require_without_otp_credential_adds_configure_totp()
    {
        var userId = SubjectId.ToString("D");
        var userJson = UserJson(
            userId,
            attributes: LocaleAttributes(),
            requiredActions: JsonStringArray("UPDATE_PASSWORD"),
            credentials: OtpCredentialList(OtpMaterial));
        var (handler, marker, logger) = CreateAdminMarker(
            userJson,
            _ => Json(HttpStatusCode.OK, CredentialsJson("password")));

        var result = await marker.SyncAsync(userId, mfaRequired: true, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.EndsWith($"/admin/realms/govcloud/users/{userId}/credentials", handler.Requests[2].Uri.AbsoluteUri, StringComparison.Ordinal);
        var writtenBody = PutBody(handler);
        Assert.DoesNotContain(OtpMaterial, writtenBody, StringComparison.Ordinal);
        using var written = JsonDocument.Parse(writtenBody);
        Assert.Equal(
            KeycloakMfaAttribute.RequiredValue,
            written.RootElement.GetProperty("attributes").GetProperty(KeycloakMfaAttribute.Name)[0].GetString());
        AssertActionCount(written.RootElement, "CONFIGURE_TOTP", 1);
        AssertActionCount(written.RootElement, "UPDATE_PASSWORD", 1);
        Assert.False(written.RootElement.TryGetProperty("credentials", out _));
        AssertOutcome(logger, "mfa-required", userId, writtenBody);
    }

    [Fact]
    public async Task Require_with_otp_credential_removes_configure_totp()
    {
        var userId = SubjectId.ToString("D");
        var userJson = UserJson(
            userId,
            attributes: LocaleAttributes(),
            requiredActions: JsonStringArray("UPDATE_PASSWORD", "CONFIGURE_TOTP", "CONFIGURE_TOTP"),
            includeAccess: true);
        var (handler, marker, logger) = CreateAdminMarker(
            userJson,
            _ => Json(HttpStatusCode.OK, OtpCredentialList(OtpMaterial)));

        var result = await marker.SyncAsync(userId, mfaRequired: true, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var writtenBody = PutBody(handler);
        Assert.DoesNotContain(OtpMaterial, writtenBody, StringComparison.Ordinal);
        Assert.DoesNotContain("manageGroupMembership", writtenBody, StringComparison.Ordinal);
        using var written = JsonDocument.Parse(writtenBody);
        Assert.Equal(
            KeycloakMfaAttribute.RequiredValue,
            written.RootElement.GetProperty("attributes").GetProperty(KeycloakMfaAttribute.Name)[0].GetString());
        AssertActionCount(written.RootElement, "CONFIGURE_TOTP", 0);
        AssertActionCount(written.RootElement, "UPDATE_PASSWORD", 1);
        Assert.False(written.RootElement.TryGetProperty("access", out _));
        AssertOutcome(logger, "mfa-required", userId, writtenBody);
    }

    [Fact]
    public async Task Clear_removes_attribute_and_configure_totp_without_deleting_otp()
    {
        var userId = SubjectId.ToString("D");
        var userJson = UserJson(
            userId,
            attributes: AttributesWithMfaMarker(),
            requiredActions: JsonStringArray("CONFIGURE_TOTP", "UPDATE_PASSWORD"),
            includeAccess: true,
            credentials: OtpCredentialList(OtpMaterial));
        var (handler, marker, logger) = CreateAdminMarker(
            userJson,
            _ => Json(HttpStatusCode.OK, OtpCredentialList(OtpMaterial)));

        var result = await marker.SyncAsync(userId, mfaRequired: false, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(HttpMethod.Get, handler.Requests[2].Method);
        Assert.DoesNotContain(handler.Requests, request => request.Method == HttpMethod.Delete);
        var writtenBody = PutBody(handler);
        Assert.DoesNotContain(OtpMaterial, writtenBody, StringComparison.Ordinal);
        using var written = JsonDocument.Parse(writtenBody);
        Assert.False(written.RootElement.GetProperty("attributes").TryGetProperty(KeycloakMfaAttribute.Name, out _));
        Assert.Equal("fa", written.RootElement.GetProperty("attributes").GetProperty("locale")[0].GetString());
        Assert.True(written.RootElement.TryGetProperty("requiredActions", out _));
        AssertActionCount(written.RootElement, "CONFIGURE_TOTP", 0);
        AssertActionCount(written.RootElement, "UPDATE_PASSWORD", 1);
        Assert.False(written.RootElement.TryGetProperty("access", out _));
        Assert.False(written.RootElement.TryGetProperty("credentials", out _));
        AssertOutcome(logger, "mfa-cleared", userId, writtenBody);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, true)]
    [InlineData(HttpStatusCode.NotFound, true)]
    [InlineData(HttpStatusCode.Redirect, true)]
    [InlineData(HttpStatusCode.BadGateway, false)]
    public async Task Credentials_lookup_failure_is_mfa_marker_failed(HttpStatusCode status, bool mfaRequired)
    {
        var userId = SubjectId.ToString("D");
        var (handler, marker, logger) = CreateAdminMarker(
            UserJson(userId, "contractor", LocaleAttributes()),
            _ => CredentialFailure(status));

        var result = await marker.SyncAsync(userId, mfaRequired, CancellationToken.None);

        Assert.Equal(IdentityErrors.MfaMarkerFailedCode, result.Error.Code);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(HttpMethod.Get, handler.Requests[2].Method);
        Assert.EndsWith($"/admin/realms/govcloud/users/{userId}/credentials", handler.Requests[2].Uri.AbsoluteUri, StringComparison.Ordinal);
        var logged = string.Join('\n', logger.Entries.Select(entry => entry.Message));
        Assert.Contains("credentials-failed", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("user-absent", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("mfa-required", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("mfa-cleared", logged, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, logged, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, result.Error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(AccessToken, logged, StringComparison.Ordinal);
        Assert.DoesNotContain(userId, logged, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unreadable_credentials_are_mfa_marker_failed()
    {
        var userId = SubjectId.ToString("D");
        var (handler, marker, logger) = CreateAdminMarker(
            UserJson(userId, attributes: LocaleAttributes()),
            _ => Json(HttpStatusCode.OK, RejectedCredentialsJson()));

        var result = await marker.SyncAsync(userId, mfaRequired: true, CancellationToken.None);

        Assert.Equal(IdentityErrors.MfaMarkerFailedCode, result.Error.Code);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(HttpMethod.Get, handler.Requests[2].Method);
        var logged = string.Join('\n', logger.Entries.Select(entry => entry.Message));
        Assert.Contains("credentials-rejected", logged, StringComparison.Ordinal);
        Assert.DoesNotContain(CredentialBodyMarker, logged, StringComparison.Ordinal);
        Assert.DoesNotContain(CredentialBodyMarker, result.Error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(userId, logged, StringComparison.Ordinal);
        Assert.DoesNotContain(AccessToken, logged, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_user_is_mfa_user_absent_without_put()
    {
        var handler = new ScriptedHandler(
            _ => Json(HttpStatusCode.OK, TokenJson()),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var marker = CreateMarker(handler, ValidOptions(), new CaptureLogger<KeycloakAdminMfaMarker>());

        var result = await marker.SyncAsync(SubjectId.ToString("D"), mfaRequired: true, CancellationToken.None);

        Assert.Equal(IdentityErrors.MfaUserAbsentCode, result.Error.Code);
        Assert.Equal(2, handler.Requests.Count);
        Assert.DoesNotContain(Secret, result.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("kc-not-a-uuid")]
    [InlineData("019a0000-0000-7000-8000-0000000000d6/admin")]
    [InlineData("")]
    public async Task Invalid_subject_does_not_call_keycloak(string subject)
    {
        var handler = new ScriptedHandler();
        var marker = CreateMarker(handler, ValidOptions(), new CaptureLogger<KeycloakAdminMfaMarker>());

        var result = await marker.SyncAsync(subject, mfaRequired: true, CancellationToken.None);

        Assert.Equal(IdentityErrors.MfaSubjectInvalidCode, result.Error.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Redirect_and_token_failure_do_not_expose_the_secret()
    {
        var redirect = new ScriptedHandler(
            _ => Json(HttpStatusCode.OK, TokenJson()),
            _ => new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri("http://evil.example/") } });
        var marker = CreateMarker(redirect, ValidOptions(), new CaptureLogger<KeycloakAdminMfaMarker>());
        var redirected = await marker.SyncAsync(SubjectId.ToString("D"), true, CancellationToken.None);
        Assert.Equal(IdentityErrors.MfaMarkerFailedCode, redirected.Error.Code);
        Assert.Equal(2, redirect.Requests.Count);
        Assert.DoesNotContain(Secret, redirected.Error.ToString(), StringComparison.Ordinal);

        var tokenFailed = new ScriptedHandler(
            _ => new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent(Secret, Encoding.UTF8, "text/plain"),
            });
        var failedLogger = new CaptureLogger<KeycloakAdminMfaMarker>();
        var failedMarker = CreateMarker(tokenFailed, ValidOptions(), failedLogger);
        var failed = await failedMarker.SyncAsync(SubjectId.ToString("D"), true, CancellationToken.None);
        Assert.Equal(IdentityErrors.MfaMarkerFailedCode, failed.Error.Code);
        Assert.DoesNotContain(Secret, failed.Error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, string.Join('\n', failedLogger.Entries.Select(entry => entry.Message)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Disabled_admin_options_do_not_call_keycloak()
    {
        var handler = new ScriptedHandler();
        var marker = CreateMarker(handler, new KeycloakAdminOptions { Enabled = false }, new CaptureLogger<KeycloakAdminMfaMarker>());

        var cleared = await marker.SyncAsync("not-a-guid", false, CancellationToken.None);
        var required = await marker.SyncAsync(SubjectId.ToString("D"), true, CancellationToken.None);

        Assert.True(cleared.IsSuccess);
        Assert.Equal(IdentityErrors.MfaMarkerUnavailableCode, required.Error.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Enrollment_machine_and_disabled_admin_do_not_call_marker()
    {
        var events = new List<string>();
        var marker = new RecordingMarker(events);
        var revoker = new RecordingRevoker(events);
        var disabled = CreateSync(marker, revoker, new KeycloakAdminOptions { Enabled = false });

        var machine = await disabled.ApplyAsync(AccountKind.Machine, SubjectId.ToString("D"), true, CancellationToken.None);
        var clear = await disabled.ApplyAsync(AccountKind.Human, SubjectId.ToString("D"), false, CancellationToken.None);
        var required = await disabled.ApplyAsync(AccountKind.Human, SubjectId.ToString("D"), true, CancellationToken.None);

        Assert.True(machine.IsSuccess);
        Assert.True(clear.IsSuccess);
        Assert.Equal(IdentityErrors.MfaMarkerUnavailableCode, required.Error.Code);
        Assert.Empty(events);
    }

    [Fact]
    public async Task Enrollment_enabled_marks_then_revokes_only_when_mfa_is_required()
    {
        var events = new List<string>();
        var marker = new RecordingMarker(events);
        var revoker = new RecordingRevoker(events);
        var sync = CreateSync(marker, revoker, ValidOptions());
        var subject = SubjectId.ToString("D");

        var required = await sync.ApplyAsync(AccountKind.Human, subject, true, CancellationToken.None);
        Assert.True(required.IsSuccess);
        Assert.Equal(["marker", "revoke"], events);
        Assert.True(marker.LastRequired);
        Assert.Equal(subject, revoker.LastSubject);

        events.Clear();
        var cleared = await sync.ApplyAsync(AccountKind.Human, subject, false, CancellationToken.None);
        Assert.True(cleared.IsSuccess);
        Assert.Equal(["marker"], events);
        Assert.False(marker.LastRequired);
    }

    [Fact]
    public async Task Enrollment_does_not_revoke_when_the_marker_fails_and_maps_revoke_failure()
    {
        var events = new List<string>();
        var marker = new RecordingMarker(events) { Failure = IdentityErrors.MfaUserAbsent() };
        var revoker = new RecordingRevoker(events);
        var sync = CreateSync(marker, revoker, ValidOptions());

        var marked = await sync.ApplyAsync(AccountKind.Human, SubjectId.ToString("D"), true, CancellationToken.None);
        Assert.Equal(IdentityErrors.MfaUserAbsentCode, marked.Error.Code);
        Assert.Equal(["marker"], events);

        marker.Failure = null;
        revoker.Exception = new InvalidOperationException("logout failed");
        var revoked = await sync.ApplyAsync(AccountKind.Human, SubjectId.ToString("D"), true, CancellationToken.None);
        Assert.Equal(IdentityErrors.MfaMarkerFailedCode, revoked.Error.Code);
        Assert.DoesNotContain(Secret, revoked.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Enrollment_propagates_cancellation_from_session_revoke()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var marker = new RecordingMarker([]);
        var revoker = new RecordingRevoker([]) { Exception = new OperationCanceledException(cts.Token) };
        var sync = CreateSync(marker, revoker, ValidOptions());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            sync.ApplyAsync(AccountKind.Human, SubjectId.ToString("D"), true, cts.Token));
    }

    private static KeycloakMfaEnrollmentSync CreateSync(
        IKeycloakMfaMarker marker,
        IKeycloakSessionRevoker revoker,
        KeycloakAdminOptions options) =>
        new(marker, revoker, Options.Create(options), NullLogger<KeycloakMfaEnrollmentSync>.Instance);

    private static KeycloakAdminMfaMarker CreateMarker(
        ScriptedHandler handler,
        KeycloakAdminOptions options,
        ILogger<KeycloakAdminMfaMarker> logger)
    {
        var client = new HttpClient(handler, disposeHandler: true);
        return new KeycloakAdminMfaMarker(client, Options.Create(options), logger);
    }

    private static KeycloakAdminOptions ValidOptions() =>
        new()
        {
            Enabled = true,
            BaseUrl = "http://127.0.0.1:8080",
            Realm = "govcloud",
            ClientId = "govcloud-identity-admin",
            ClientSecret = Secret,
        };

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    private static (ScriptedHandler Handler, KeycloakAdminMfaMarker Marker, CaptureLogger<KeycloakAdminMfaMarker> Logger) CreateAdminMarker(
        string userJson,
        Func<HttpRequestMessage, HttpResponseMessage> credentials)
    {
        var logger = new CaptureLogger<KeycloakAdminMfaMarker>();
        var handler = new ScriptedHandler(
            _ => Json(HttpStatusCode.OK, TokenJson()),
            _ => Json(HttpStatusCode.OK, userJson),
            credentials,
            _ => new HttpResponseMessage(HttpStatusCode.NoContent));
        return (handler, CreateMarker(handler, ValidOptions(), logger), logger);
    }

    private static string PutBody(ScriptedHandler handler)
    {
        Assert.Equal(HttpMethod.Put, handler.Requests[3].Method);
        var body = handler.Requests[3].Body;
        Assert.NotNull(body);
        return body;
    }

    private static void AssertOutcome(
        CaptureLogger<KeycloakAdminMfaMarker> logger,
        string outcome,
        string userId,
        string writtenBody)
    {
        var logged = string.Join('\n', logger.Entries.Select(entry => entry.Message));
        Assert.Contains(outcome, logged, StringComparison.Ordinal);
        Assert.DoesNotContain(userId, logged, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, logged, StringComparison.Ordinal);
        Assert.DoesNotContain(AccessToken, logged, StringComparison.Ordinal);
        Assert.DoesNotContain(OtpMaterial, logged, StringComparison.Ordinal);
        Assert.DoesNotContain(writtenBody, logged, StringComparison.Ordinal);
    }

    private static void AssertActionCount(JsonElement user, string action, int expected)
    {
        var count = 0;
        if (user.TryGetProperty("requiredActions", out var actions) && actions.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in actions.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && item.GetString() == action)
                {
                    count++;
                }
            }
        }

        Assert.Equal(expected, count);
    }

    private static string TokenJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("access_token", AccessToken);
            writer.WriteString("token_type", "Bearer");
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string LocaleAttributes()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("locale");
            writer.WriteStartArray();
            writer.WriteStringValue("fa");
            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string JsonStringArray(params string[] values)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartArray();
            foreach (var value in values)
            {
                writer.WriteStringValue(value);
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string CredentialsJson(params string[] types)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartArray();
            foreach (var type in types)
            {
                writer.WriteStartObject();
                writer.WriteString("type", type);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string OtpCredentialList(string material)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartArray();
            writer.WriteStartObject();
            writer.WriteString("type", "password");
            writer.WriteEndObject();
            writer.WriteStartObject();
            writer.WriteString("type", "otp");
            writer.WriteString("credentialData", material);
            writer.WriteEndObject();
            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string RejectedCredentialsJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("marker", CredentialBodyMarker);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static HttpResponseMessage CredentialFailure(HttpStatusCode status)
    {
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(Secret, Encoding.UTF8, "text/plain"),
        };
        if (status == HttpStatusCode.Redirect)
        {
            response.Headers.Location = new Uri("http://127.0.0.1/keycloak-redirect");
        }

        return response;
    }

    private static string AttributesWithMfaMarker()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WritePropertyName(KeycloakMfaAttribute.Name);
            writer.WriteStartArray();
            writer.WriteStringValue(KeycloakMfaAttribute.RequiredValue);
            writer.WriteEndArray();
            writer.WritePropertyName("locale");
            writer.WriteStartArray();
            writer.WriteStringValue("fa");
            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string UserJson(
        string? id = null,
        string? username = null,
        string attributes = "{}",
        string? requiredActions = null,
        bool includeAccess = false,
        string? credentials = null)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            if (id is not null)
            {
                writer.WriteString("id", id);
            }

            if (username is not null)
            {
                writer.WriteString("username", username);
            }

            writer.WritePropertyName("attributes");
            using (var attributesDocument = JsonDocument.Parse(attributes))
            {
                attributesDocument.RootElement.WriteTo(writer);
            }

            if (requiredActions is not null)
            {
                writer.WritePropertyName("requiredActions");
                using (var actionsDocument = JsonDocument.Parse(requiredActions))
                {
                    actionsDocument.RootElement.WriteTo(writer);
                }
            }

            if (includeAccess)
            {
                writer.WritePropertyName("access");
                writer.WriteStartObject();
                writer.WriteBoolean("manageGroupMembership", true);
                writer.WriteBoolean("view", true);
                writer.WriteBoolean("manage", true);
                writer.WriteEndObject();
            }

            if (credentials is not null)
            {
                writer.WritePropertyName("credentials");
                using (var credentialsDocument = JsonDocument.Parse(credentials))
                {
                    credentialsDocument.RootElement.WriteTo(writer);
                }
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private sealed class RecordingMarker(List<string> events) : IKeycloakMfaMarker
    {
        public Error? Failure { get; set; }

        public bool? LastRequired { get; private set; }

        public Task<Result> SyncAsync(string keycloakSubjectId, bool mfaRequired, CancellationToken cancellationToken)
        {
            events.Add("marker");
            LastRequired = mfaRequired;
            return Task.FromResult(Failure is { } error ? Result.Failure(error) : Result.Success());
        }
    }

    private sealed class RecordingRevoker(List<string> events) : IKeycloakSessionRevoker
    {
        public Exception? Exception { get; set; }

        public string? LastSubject { get; private set; }

        public Task RevokeAllSessionsAsync(string keycloakSubjectId, CancellationToken cancellationToken)
        {
            events.Add("revoke");
            LastSubject = keycloakSubjectId;
            cancellationToken.ThrowIfCancellationRequested();
            if (Exception is not null)
            {
                throw Exception;
            }

            return Task.CompletedTask;
        }
    }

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
                request.Headers.Authorization?.Parameter,
                body));

            if (_steps.Count == 0)
            {
                throw new InvalidOperationException("Unexpected Keycloak request.");
            }

            return _steps.Dequeue()(request);
        }
    }

    private sealed record RecordedRequest(HttpMethod Method, Uri Uri, string? AuthorizationParameter, string? Body);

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
            Entries.Add((logLevel, formatter(state, exception) + exception));
    }
}
