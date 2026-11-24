using System.IdentityModel.Tokens.Jwt;
using GovCloud.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace GovCloud.Host;

internal static class GovCloudAuthenticationExtensions
{
    private static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    public static IServiceCollection AddGovCloudAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
        services.AddSingleton<IValidateOptions<JwtAuthenticationOptions>, JwtAuthenticationOptionsValidator>();
        services.AddOptions<JwtAuthenticationOptions>()
            .Bind(configuration.GetSection(JwtAuthenticationOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<LocalAccountJwtBearerEvents>();

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptionsMonitor<JwtAuthenticationOptions>>((bearerOptions, jwtOptionsMonitor) =>
            {
                var jwt = jwtOptionsMonitor.Get(Options.DefaultName);
                bearerOptions.MapInboundClaims = false;
                bearerOptions.SaveToken = false;
                bearerOptions.Authority = jwt.Authority;
                bearerOptions.Audience = jwt.Audience;
                bearerOptions.RequireHttpsMetadata = jwt.RequireHttpsMetadata;
                bearerOptions.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,
                    ValidIssuer = jwt.Authority,
                    ValidAudience = jwt.Audience,
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                    ClockSkew = ClockSkew,
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                    RoleClaimType = GovCloudClaimTypes.BusinessRole,
                };
            })
            .Configure<LocalAccountJwtBearerEvents>((bearerOptions, events) =>
            {
                bearerOptions.Events = events;
            });

        services.AddAuthorization(options =>
        {
            var requireAuthenticated = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();
            options.DefaultPolicy = requireAuthenticated;
            options.FallbackPolicy = requireAuthenticated;
        });

        return services;
    }

    public static WebApplication UseGovCloudAuthentication(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseAuthentication();
        app.UseAuthorization();
        return app;
    }
}
