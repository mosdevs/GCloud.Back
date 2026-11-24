using GovCloud.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace GovCloud.Host;

/// <summary>
/// Test-only probe for P052. Off by default (<c>Features:AuthProbe</c>). Not a business API.
/// </summary>
internal static class AuthProbeEndpoint
{
    internal const string Route = "/api/v1/samples/current-user";
    internal const string FeaturePath = "Features:AuthProbe";

    public static IEndpointRouteBuilder MapAuthProbeEndpoint(
        this IEndpointRouteBuilder endpoints,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(configuration);

        if (!configuration.GetValue(FeaturePath, false))
        {
            return endpoints;
        }

        endpoints.MapGet(Route, (ICurrentUser user) =>
            {
                if (!user.IsAuthenticated || user.Account is null)
                {
                    return Results.Unauthorized();
                }

                return Results.Json(new
                {
                    userAccountId = user.Account.UserAccountId,
                    displayName = user.Account.DisplayName,
                    kind = user.Account.Kind.ToString(),
                    roleCodes = user.Account.Roles.Select(role => role.RoleCode).ToArray(),
                    tokenRoleHints = user.TokenRoleHints,
                });
            })
            .WithName("CurrentUserProbe")
            .WithTags("نمونه")
            .ExcludeFromDescription()
            .RequireAuthorization()
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return endpoints;
    }
}
