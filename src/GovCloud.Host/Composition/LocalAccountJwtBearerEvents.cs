using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Claims;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GovCloud.Host;

internal sealed class LocalAccountJwtBearerEvents : JwtBearerEvents
{
    private const int MaxSubjectLength = 128;
    private const int MaxHintCount = 8;
    private const int MaxHintLength = 128;

    private readonly ConcurrentDictionary<string, long> _seenSuccessJtis = new(StringComparer.Ordinal);

    public override Task AuthenticationFailed(AuthenticationFailedContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<LocalAccountJwtBearerEvents>>();
        logger.LogWarning("JWT authentication failed.");
        return Task.CompletedTask;
    }

    public override Task Challenge(JwtBearerChallengeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.HandleResponse();
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;

        var header = string.IsNullOrEmpty(context.Error)
            ? "Bearer"
            : "Bearer error=\"invalid_token\"";
        context.Response.Headers.WWWAuthenticate = header;
        return Task.CompletedTask;
    }

    public override async Task TokenValidated(TokenValidatedContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var subjectClaims = context.Principal?.FindAll(GovCloudClaimTypes.Subject).ToArray() ?? [];
        if (subjectClaims.Length != 1)
        {
            context.Fail("missing-subject");
            return;
        }

        var subject = subjectClaims[0].Value;
        if (string.IsNullOrWhiteSpace(subject)
            || subject.Any(char.IsWhiteSpace)
            || subject.Contains('\r', StringComparison.Ordinal)
            || subject.Contains('\n', StringComparison.Ordinal)
            || subject.Length > MaxSubjectLength)
        {
            context.Fail("missing-subject");
            return;
        }

        var query = context.HttpContext.RequestServices.GetRequiredService<ILocalAccountBySubjectQuery>();
        LocalAccountLookup lookup;
        try
        {
            lookup = await query.FindAsync(subject.Trim(), context.HttpContext.RequestAborted);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<LocalAccountJwtBearerEvents>>();
            logger.LogWarning(exception, "Local account lookup failed during JWT validation.");
            context.Fail("local-account-unavailable");
            return;
        }

        if (lookup.Status is not LocalAccountLookupStatus.Active || lookup.Account is null)
        {
            if (lookup.Status is LocalAccountLookupStatus.Missing or LocalAccountLookupStatus.Disabled)
            {
                await TryRecordLoginFailureAsync(context, lookup.UserAccountId);
            }

            context.Fail("local-account-rejected");
            return;
        }

        var account = lookup.Account;
        if (MfaTokenEvidence.IsRequired(account) && !MfaTokenEvidence.HasPasswordAndOtp(context.Principal))
        {
            await TryRecordLoginFailureAsync(context, account.UserAccountId);
            await TryRequireMfaAsync(context, account);
            context.Fail("mfa-required");
            return;
        }

        account = account with { MfaSatisfied = MfaTokenEvidence.HasPasswordAndOtp(context.Principal) };
        var admission = context.HttpContext.RequestServices.GetService<IIdentitySessionAdmission>();
        if (account.Kind == AccountKindDto.Human && admission is { Enabled: true })
        {
            try
            {
                var sessionClaims = context.Principal?.FindAll("sid").ToArray() ?? [];
                if (sessionClaims.Length != 1 || !await admission.IsActiveAsync(subject, sessionClaims[0].Value, context.HttpContext.RequestAborted))
                {
                    context.Fail("session-not-active");
                    return;
                }
            }
            catch (OperationCanceledException) when (context.HttpContext.RequestAborted.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                context.Fail("session-unavailable");
                return;
            }
        }

        var hints = ReadTokenRoleHints(context.Principal);
        context.HttpContext.Items[CurrentUserItems.Account] = account;
        context.HttpContext.Items[CurrentUserItems.Hints] = hints;

        var identity = new ClaimsIdentity(
            [
                new Claim(GovCloudClaimTypes.Subject, account.KeycloakSubjectId),
                new Claim(GovCloudClaimTypes.UserAccountId, account.UserAccountId.ToString("D")),
            ],
            authenticationType: JwtBearerDefaults.AuthenticationScheme,
            nameType: GovCloudClaimTypes.Subject,
            roleType: GovCloudClaimTypes.BusinessRole);

        foreach (var hint in hints)
        {
            identity.AddClaim(new Claim(GovCloudClaimTypes.TokenRoleHint, hint));
        }

        context.Principal = new ClaimsPrincipal(identity);
        await TryRecordLoginSuccessAsync(context, account);
    }

    private static async Task TryRequireMfaAsync(TokenValidatedContext context, AuthenticatedAccount account)
    {
        // Existing internal accounts may predate the remote marker. Deny their current token first;
        // enrollment and logout arrange a fresh OTP login, never admission of the old session.
        var sync = context.HttpContext.RequestServices.GetService<IMfaEnrollmentSync>();
        if (sync is null)
        {
            return;
        }

        try
        {
            var result = await sync.ApplyAsync(AccountKind.Human, account.KeycloakSubjectId, true, context.HttpContext.RequestAborted);
            if (result.IsFailure)
            {
                var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<LocalAccountJwtBearerEvents>>();
                logger.LogWarning("Required MFA enrollment is unavailable. Outcome={Outcome}", result.Error.Code);
            }
        }
        catch (OperationCanceledException) when (context.HttpContext.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<LocalAccountJwtBearerEvents>>();
            logger.LogWarning("Required MFA enrollment failed. Outcome={Outcome}", "mfa-enrollment-failed");
        }
    }

    private async Task TryRecordLoginFailureAsync(TokenValidatedContext context, Guid? userAccountId)
    {
        try
        {
            var loginAudit = context.HttpContext.RequestServices.GetRequiredService<LoginAudit>();
            var result = await loginAudit.RecordFailureAsync(
                userAccountId,
                ClientIp(context.HttpContext),
                TraceId(),
                context.HttpContext.RequestAborted);
            if (result.IsFailure)
            {
                var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<LocalAccountJwtBearerEvents>>();
                logger.LogWarning(
                    "Login failure audit was not written. Code={Code}",
                    result.Error.Code);
            }
        }
        catch (OperationCanceledException) when (context.HttpContext.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<LocalAccountJwtBearerEvents>>();
            logger.LogWarning(exception, "Login failure audit threw.");
        }
    }

    private async Task TryRecordLoginSuccessAsync(TokenValidatedContext context, AuthenticatedAccount account)
    {
        var jti = context.Principal?.FindFirst("jti")?.Value
            ?? context.SecurityToken?.Id;
        if (string.IsNullOrWhiteSpace(jti))
        {
            return;
        }

        PruneExpiredSuccessJtis();
        var expiresAt = context.SecurityToken?.ValidTo.ToUniversalTime() ?? DateTime.UtcNow.AddHours(1);
        var expiresUnix = new DateTimeOffset(expiresAt).ToUnixTimeSeconds();
        if (!_seenSuccessJtis.TryAdd(jti, expiresUnix))
        {
            return;
        }

        try
        {
            var loginAudit = context.HttpContext.RequestServices.GetRequiredService<LoginAudit>();
            var result = await loginAudit.RecordSuccessAsync(
                account,
                ClientIp(context.HttpContext),
                TraceId(),
                context.HttpContext.RequestAborted);
            if (result.IsFailure)
            {
                _seenSuccessJtis.TryRemove(jti, out _);
                var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<LocalAccountJwtBearerEvents>>();
                logger.LogWarning(
                    "Login success audit was not written. Code={Code}",
                    result.Error.Code);
            }
        }
        catch (OperationCanceledException) when (context.HttpContext.RequestAborted.IsCancellationRequested)
        {
            _seenSuccessJtis.TryRemove(jti, out _);
            throw;
        }
        catch (Exception exception)
        {
            _seenSuccessJtis.TryRemove(jti, out _);
            var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<LocalAccountJwtBearerEvents>>();
            logger.LogWarning(exception, "Login success audit threw.");
        }
    }

    private void PruneExpiredSuccessJtis()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        foreach (var pair in _seenSuccessJtis)
        {
            if (pair.Value <= now)
            {
                _seenSuccessJtis.TryRemove(pair.Key, out _);
            }
        }
    }

    private static string? ClientIp(HttpContext httpContext)
    {
        var address = httpContext.Connection.RemoteIpAddress;
        if (address is null)
        {
            return null;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.ToString();
    }

    private static string? TraceId()
    {
        var activityId = Activity.Current?.TraceId.ToString();
        if (string.IsNullOrWhiteSpace(activityId) || activityId.Length > 128)
        {
            return null;
        }

        return activityId;
    }

    private static IReadOnlyList<string> ReadTokenRoleHints(ClaimsPrincipal? principal)
    {
        if (principal is null)
        {
            return [];
        }

        var values = principal
            .FindAll(GovCloudClaimTypes.TokenRoleHint)
            .Select(claim => claim.Value)
            .ToArray();

        if (values.Length == 0)
        {
            return [];
        }

        if (values.Length > MaxHintCount || values.Any(value => value.Length > MaxHintLength))
        {
            return [];
        }

        return values;
    }
}
