using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Identity.Infrastructure;

internal sealed class KeycloakAdminOptionsValidator : IValidateOptions<KeycloakAdminOptions>
{
    public ValidateOptionsResult Validate(string? name, KeycloakAdminOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Check(options);
    }

    internal static ValidateOptionsResult Check(KeycloakAdminOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!options.Enabled)
        {
            return ValidateOptionsResult.Success;
        }

        if (!IsAbsoluteHttpUrl(options.BaseUrl))
        {
            return ValidateOptionsResult.Fail(
                "Identity:KeycloakAdmin:BaseUrl must be an absolute http or https URL without user info, query, or fragment when Enabled is true.");
        }

        if (!IsSafeToken(options.Realm))
        {
            return ValidateOptionsResult.Fail(
                "Identity:KeycloakAdmin:Realm is required when Enabled is true and must contain only letters, digits, '.', '-', or '_'.");
        }

        if (!IsSafeToken(options.ClientId))
        {
            return ValidateOptionsResult.Fail(
                "Identity:KeycloakAdmin:ClientId is required when Enabled is true and must contain only letters, digits, '.', '-', or '_'.");
        }

        if (!IsSecret(options.ClientSecret))
        {
            return ValidateOptionsResult.Fail(
                "Identity:KeycloakAdmin:ClientSecret is required when Enabled is true.");
        }

        return ValidateOptionsResult.Success;
    }

    private static bool IsAbsoluteHttpUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri))
        {
            return false;
        }

        return uri.Scheme is "http" or "https"
            && string.IsNullOrEmpty(uri.UserInfo)
            && string.IsNullOrEmpty(uri.Query)
            && string.IsNullOrEmpty(uri.Fragment);
    }

    private static bool IsSafeToken(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (trimmed.Length is 0 or > 128)
        {
            return false;
        }

        foreach (var character in trimmed)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not ('.' or '-' or '_'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsSecret(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        return trimmed.Length is > 0 and <= 512
            && !trimmed.Contains('\r')
            && !trimmed.Contains('\n');
    }
}
