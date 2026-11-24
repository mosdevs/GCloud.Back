using System.Security.Claims;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GovCloud.Host;

internal sealed class LocalAccountJwtBearerEvents : JwtBearerEvents
{
    private const int MaxSubjectLength = 128;
    private const int MaxHintCount = 8;
    private const int MaxHintLength = 128;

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
            context.Fail("local-account-rejected");
            return;
        }

        var account = lookup.Account;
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
