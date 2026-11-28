using System.Net;
using System.Net.Http.Headers;
using System.Text;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Identity.Infrastructure;

/// <summary>
/// Sets or clears the govcloud MFA attribute and the CONFIGURE_TOTP required action.
/// OTP credentials are read only to detect enrollment and are left in place. Outcome is logged without the user document, token, or secret.
/// </summary>
internal sealed class KeycloakAdminMfaMarker(
    HttpClient httpClient,
    IOptions<KeycloakAdminOptions> options,
    ILogger<KeycloakAdminMfaMarker> logger) : IKeycloakMfaMarker
{
    private const string OutcomeRequired = "mfa-required";

    private const string OutcomeCleared = "mfa-cleared";

    public async Task<Result> SyncAsync(
        string keycloakSubjectId,
        bool mfaRequired,
        CancellationToken cancellationToken)
    {
        var current = options.Value;
        if (!KeycloakAdminHttp.IsRemoteAdminConfigured(current))
        {
            cancellationToken.ThrowIfCancellationRequested();
            return mfaRequired
                ? Result.Failure(IdentityErrors.MfaMarkerUnavailable())
                : Result.Success();
        }

        if (!TryNormalizeSubject(keycloakSubjectId, out var userPathId))
        {
            return Result.Failure(IdentityErrors.MfaSubjectInvalid());
        }

        try
        {
            var accessToken = await KeycloakAdminHttp.RequestAccessTokenAsync(
                httpClient,
                current,
                cancellationToken);
            var document = await ReadUserDocumentAsync(current, accessToken, userPathId, cancellationToken);
            if (document.IsFailure)
            {
                return Result.Failure(document.Error);
            }

            var credentials = await ReadCredentialsDocumentAsync(current, accessToken, userPathId, cancellationToken);
            if (credentials.IsFailure)
            {
                return Result.Failure(credentials.Error);
            }

            var hasOtp = KeycloakMfaAttribute.HasOtpCredential(credentials.Value);
            if (hasOtp is null)
            {
                logger.LogWarning(
                    "Keycloak MFA credential document was rejected. Outcome={Outcome}",
                    "credentials-rejected");
                return Result.Failure(IdentityErrors.MfaMarkerFailed());
            }

            var updated = KeycloakMfaAttribute.WithRequirement(document.Value, mfaRequired, hasOtp.Value);
            if (updated is null)
            {
                logger.LogWarning(
                    "Keycloak user document could not be updated for MFA. Outcome={Outcome}",
                    "document-rejected");
                return Result.Failure(IdentityErrors.MfaMarkerFailed());
            }

            var written = await PutUserAsync(current, accessToken, userPathId, updated, cancellationToken);
            if (written.IsSuccess)
            {
                logger.LogInformation(
                    "Keycloak MFA marker completed. Outcome={Outcome}",
                    mfaRequired ? OutcomeRequired : OutcomeCleared);
            }

            return written;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (KeycloakSessionRevokeException exception)
        {
            logger.LogWarning(
                exception,
                "Keycloak MFA marker failed. Outcome={Outcome}",
                "marker-failed");
            return Result.Failure(IdentityErrors.MfaMarkerFailed());
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(
                exception,
                "Keycloak MFA marker transport failed. Outcome={Outcome}",
                "transport-failed");
            return Result.Failure(IdentityErrors.MfaMarkerFailed());
        }
    }

    private Task<Result<string>> ReadUserDocumentAsync(
        KeycloakAdminOptions current,
        string accessToken,
        string userId,
        CancellationToken cancellationToken) =>
        ReadDocumentAsync(
            UserEndpoint(current, userId),
            accessToken,
            notFoundIsAbsent: true,
            failureReason: "Keycloak MFA user lookup failed.",
            failureOutcome: "lookup-failed",
            cancellationToken);

    private Task<Result<string>> ReadCredentialsDocumentAsync(
        KeycloakAdminOptions current,
        string accessToken,
        string userId,
        CancellationToken cancellationToken) =>
        ReadDocumentAsync(
            UserEndpoint(current, userId, "/credentials"),
            accessToken,
            notFoundIsAbsent: false,
            failureReason: "Keycloak MFA credential lookup failed.",
            failureOutcome: "credentials-failed",
            cancellationToken);

    private async Task<Result<string>> ReadDocumentAsync(
        Uri uri,
        string accessToken,
        bool notFoundIsAbsent,
        string failureReason,
        string failureOutcome,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (notFoundIsAbsent && response.StatusCode == HttpStatusCode.NotFound)
        {
            await KeycloakAdminHttp.DrainAsync(response.Content, cancellationToken);
            logger.LogInformation(
                "Keycloak user was absent during MFA marker sync. Outcome={Outcome}",
                "user-absent");
            return Result.Failure<string>(IdentityErrors.MfaUserAbsent());
        }

        if (KeycloakAdminHttp.IsRedirect(response.StatusCode) || response.StatusCode != HttpStatusCode.OK)
        {
            await KeycloakAdminHttp.DrainAsync(response.Content, cancellationToken);
            logger.LogWarning(
                "{Reason} Status={Status} Outcome={Outcome}",
                failureReason,
                (int)response.StatusCode,
                failureOutcome);
            return Result.Failure<string>(IdentityErrors.MfaMarkerFailed());
        }

        var body = await KeycloakAdminHttp.ReadLimitedAsync(response.Content, cancellationToken);
        return Result.Success(body);
    }

    private async Task<Result> PutUserAsync(
        KeycloakAdminOptions current,
        string accessToken,
        string userId,
        string userJson,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Put,
            UserEndpoint(current, userId))
        {
            Content = new StringContent(userJson, Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (response.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.OK)
        {
            await KeycloakAdminHttp.DrainAsync(response.Content, cancellationToken);
            return Result.Success();
        }

        await KeycloakAdminHttp.DrainAsync(response.Content, cancellationToken);
        logger.LogWarning(
            "Keycloak MFA user update failed. Status={Status} Outcome={Outcome}",
            (int)response.StatusCode,
            KeycloakAdminHttp.IsRedirect(response.StatusCode) ? "redirect" : "update-failed");
        return Result.Failure(IdentityErrors.MfaMarkerFailed());
    }

    private static Uri UserEndpoint(KeycloakAdminOptions current, string userId, string suffix = "") =>
        KeycloakAdminHttp.Endpoint(
            current,
            $"/admin/realms/{Uri.EscapeDataString(current.Realm.Trim())}/users/{Uri.EscapeDataString(userId)}{suffix}");

    private static bool TryNormalizeSubject(string? keycloakSubjectId, out string userPathId)
    {
        userPathId = string.Empty;
        if (string.IsNullOrWhiteSpace(keycloakSubjectId)
            || keycloakSubjectId.AsSpan().IndexOfAny("/\\?#") >= 0
            || !Guid.TryParse(keycloakSubjectId.Trim(), out var userId))
        {
            return false;
        }

        userPathId = userId.ToString("D");
        return true;
    }
}
