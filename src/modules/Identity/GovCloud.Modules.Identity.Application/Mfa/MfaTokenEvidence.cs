using System.Security.Claims;
using System.Text.Json;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;

namespace GovCloud.Modules.Identity.Application;

/// <summary>Use only after signature, issuer, audience and lifetime validation. ACR and role claims are not MFA evidence.</summary>
public static class MfaTokenEvidence
{
    public static bool IsRequired(AuthenticatedAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return account.Kind == AccountKindDto.Human
            && (account.MfaRequired || account.Roles.Any(role => MfaRequirement.RoleRequiresMfa(role.RoleCode)));
    }

    public static bool HasPasswordAndOtp(ClaimsPrincipal? principal)
    {
        if (principal is null)
        {
            return false;
        }

        var methods = new HashSet<string>(StringComparer.Ordinal);
        var claims = principal.FindAll("amr").ToArray();
        if (claims.Length is 0 or > 16)
        {
            return false;
        }

        foreach (var claim in claims)
        {
            if (claim.Value.Length is 0 or > 512)
            {
                return false;
            }

            if (!claim.Value.StartsWith('['))
            {
                if (!AddMethod(methods, claim.Value))
                {
                    return false;
                }

                continue;
            }

            try
            {
                using var document = JsonDocument.Parse(claim.Value, new JsonDocumentOptions { MaxDepth = 2 });
                if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() > 16)
                {
                    return false;
                }

                foreach (var method in document.RootElement.EnumerateArray())
                {
                    if (method.ValueKind != JsonValueKind.String || !AddMethod(methods, method.GetString()!))
                    {
                        return false;
                    }
                }
            }
            catch (JsonException)
            {
                return false;
            }
        }

        return methods.Contains("pwd") && methods.Contains("otp");
    }

    private static bool AddMethod(HashSet<string> methods, string value)
    {
        if (value.Length is 0 or > 64 || value.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('-' or '_' or '.')))
        {
            return false;
        }

        methods.Add(value);
        return true;
    }
}
