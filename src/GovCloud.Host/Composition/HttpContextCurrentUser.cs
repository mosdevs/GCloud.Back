using GovCloud.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Http;

namespace GovCloud.Host;

internal sealed class HttpContextCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public bool IsAuthenticated => Account is not null;

    public AuthenticatedAccount? Account
    {
        get
        {
            var httpContext = httpContextAccessor.HttpContext;
            if (httpContext is null)
            {
                return null;
            }

            return httpContext.Items.TryGetValue(CurrentUserItems.Account, out var value)
                ? value as AuthenticatedAccount
                : null;
        }
    }

    public IReadOnlyList<string> TokenRoleHints
    {
        get
        {
            var httpContext = httpContextAccessor.HttpContext;
            if (httpContext is null)
            {
                return [];
            }

            return httpContext.Items.TryGetValue(CurrentUserItems.Hints, out var value)
                && value is IReadOnlyList<string> hints
                    ? hints
                    : [];
        }
    }
}
