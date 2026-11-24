using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace GovCloud.Host.IntegrationTests.Authentication;

public sealed class JwtAuthenticationOptionsValidatorTests
{
    [Fact]
    public void Empty_authority_fails()
    {
        var result = Validate(new JwtAuthenticationOptions
        {
            Authority = "",
            Audience = "govcloud-api",
            RequireHttpsMetadata = true,
        });

        Assert.True(result.Failed);
    }

    [Fact]
    public void Trailing_slash_fails()
    {
        var result = Validate(new JwtAuthenticationOptions
        {
            Authority = "https://auth.example/realms/govcloud/",
            Audience = "govcloud-api",
            RequireHttpsMetadata = true,
        });

        Assert.True(result.Failed);
        Assert.Contains("trailing slash", string.Join(' ', result.Failures), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Userinfo_fails_without_echoing_uri()
    {
        var result = Validate(new JwtAuthenticationOptions
        {
            Authority = "https://user:pass@auth.example/realms/govcloud",
            Audience = "govcloud-api",
            RequireHttpsMetadata = true,
        });

        Assert.True(result.Failed);
        var message = string.Join(' ', result.Failures);
        Assert.Contains("userinfo", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("user:pass", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Audience_with_whitespace_fails()
    {
        var result = Validate(new JwtAuthenticationOptions
        {
            Authority = "https://auth.example/realms/govcloud",
            Audience = "gov cloud",
            RequireHttpsMetadata = true,
        });

        Assert.True(result.Failed);
    }

    [Fact]
    public void Production_rejects_http_and_disabled_https_metadata()
    {
        var http = Validate(
            new JwtAuthenticationOptions
            {
                Authority = "http://127.0.0.1:8080/realms/govcloud",
                Audience = "govcloud-api",
                RequireHttpsMetadata = false,
            },
            Environments.Production);

        Assert.True(http.Failed);

        var metadata = Validate(
            new JwtAuthenticationOptions
            {
                Authority = "https://auth.example/realms/govcloud",
                Audience = "govcloud-api",
                RequireHttpsMetadata = false,
            },
            Environments.Production);

        Assert.True(metadata.Failed);
    }

    [Fact]
    public void Development_allows_loopback_http()
    {
        var result = Validate(
            new JwtAuthenticationOptions
            {
                Authority = "http://127.0.0.1:8080/realms/govcloud",
                Audience = "govcloud-api",
                RequireHttpsMetadata = false,
            },
            Environments.Development);

        Assert.False(result.Failed);
    }

    [Fact]
    public void Development_rejects_non_loopback_http()
    {
        var result = Validate(
            new JwtAuthenticationOptions
            {
                Authority = "http://example.com/realms/govcloud",
                Audience = "govcloud-api",
                RequireHttpsMetadata = false,
            },
            Environments.Development);

        Assert.True(result.Failed);
    }

    private static Microsoft.Extensions.Options.ValidateOptionsResult Validate(
        JwtAuthenticationOptions options,
        string? environmentName = null)
    {
        var validator = new JwtAuthenticationOptionsValidator(
            new StubHostEnvironment(environmentName ?? Environments.Development));
        return validator.Validate(Microsoft.Extensions.Options.Options.DefaultName, options);
    }

    private sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "GovCloud.Host.Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
