using GovCloud.Modules.Identity.Application;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace GovCloud.Host.IntegrationTests.Authentication;

public sealed class AuthenticationApiFactory : WebApplicationFactory<Program>
{
    internal JwtTestKeys Keys { get; } = new();

    internal FakeLocalAccountBySubjectQuery Accounts { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["ConnectionStrings:Primary"] = "",
                ["ConnectionStrings:RabbitMq"] = "",
                ["Authentication:Jwt:Authority"] = JwtTestKeys.Authority,
                ["Authentication:Jwt:Audience"] = JwtTestKeys.Audience,
                ["Authentication:Jwt:RequireHttpsMetadata"] = "true",
                ["Features:AuthProbe"] = "true",
            });
        });

        builder.ConfigureTestServices(services =>
        {
            CoordinatedTestHost.Register(services);
            services.RemoveAll<ILocalAccountBySubjectQuery>();
            services.AddSingleton<ILocalAccountBySubjectQuery>(Accounts);

            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                var configuration = new OpenIdConnectConfiguration
                {
                    Issuer = JwtTestKeys.Authority,
                };
                configuration.SigningKeys.Add(Keys.SecurityKey);

                options.Configuration = configuration;
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
                options.TokenValidationParameters.IssuerSigningKey = Keys.SecurityKey;
                options.TokenValidationParameters.ValidIssuer = JwtTestKeys.Authority;
                options.TokenValidationParameters.ValidAudience = JwtTestKeys.Audience;
            });
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Keys.Dispose();
        }

        base.Dispose(disposing);
    }
}
