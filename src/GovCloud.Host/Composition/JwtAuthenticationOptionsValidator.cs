using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GovCloud.Host;

internal sealed class JwtAuthenticationOptionsValidator(IHostEnvironment environment)
    : IValidateOptions<JwtAuthenticationOptions>
{
    private const int MaxAudienceLength = 200;

    public ValidateOptionsResult Validate(string? name, JwtAuthenticationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.Authority))
        {
            return ValidateOptionsResult.Fail("Authentication:Jwt:Authority is required.");
        }

        if (!Uri.TryCreate(options.Authority, UriKind.Absolute, out var authority)
            || (authority.Scheme != Uri.UriSchemeHttp && authority.Scheme != Uri.UriSchemeHttps))
        {
            return ValidateOptionsResult.Fail("Authentication:Jwt:Authority must be an absolute http or https URI.");
        }

        if (!string.IsNullOrEmpty(authority.UserInfo))
        {
            return ValidateOptionsResult.Fail("Authentication:Jwt:Authority must not include userinfo.");
        }

        if (!string.IsNullOrEmpty(authority.Query) || !string.IsNullOrEmpty(authority.Fragment))
        {
            return ValidateOptionsResult.Fail("Authentication:Jwt:Authority must not include query or fragment.");
        }

        if (options.Authority.EndsWith('/'))
        {
            return ValidateOptionsResult.Fail("Authentication:Jwt:Authority must not end with a trailing slash.");
        }

        if (string.IsNullOrWhiteSpace(options.Audience)
            || options.Audience.Any(char.IsWhiteSpace)
            || options.Audience.Length > MaxAudienceLength)
        {
            return ValidateOptionsResult.Fail(
                "Authentication:Jwt:Audience is required, must not contain whitespace, and must be at most 200 characters.");
        }

        var isLoopback = authority.IsLoopback
            || string.Equals(authority.Host, "localhost", StringComparison.OrdinalIgnoreCase)
            || string.Equals(authority.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
            || string.Equals(authority.Host, "::1", StringComparison.OrdinalIgnoreCase);

        if (options.RequireHttpsMetadata && authority.Scheme != Uri.UriSchemeHttps)
        {
            return ValidateOptionsResult.Fail(
                "Authentication:Jwt:RequireHttpsMetadata requires an https Authority.");
        }

        if (!options.RequireHttpsMetadata && !isLoopback)
        {
            return ValidateOptionsResult.Fail(
                "Authentication:Jwt:RequireHttpsMetadata can be false only for loopback Authority hosts.");
        }

        if (environment.IsProduction()
            && (authority.Scheme != Uri.UriSchemeHttps || !options.RequireHttpsMetadata))
        {
            return ValidateOptionsResult.Fail(
                "Production Authentication:Jwt requires https Authority and RequireHttpsMetadata=true.");
        }

        return ValidateOptionsResult.Success;
    }
}
