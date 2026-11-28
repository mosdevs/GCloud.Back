using System.Net;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Identity.Infrastructure;

public static class IdentityServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton<IValidateOptions<ContractorInvitationOptions>, ContractorInvitationOptionsValidator>();
        services.AddOptions<ContractorInvitationOptions>()
            .Bind(configuration.GetSection(ContractorInvitationOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<KeycloakAdminOptions>, KeycloakAdminOptionsValidator>();
        services.AddOptions<KeycloakAdminOptions>()
            .Bind(configuration.GetSection(KeycloakAdminOptions.SectionName))
            .ValidateOnStart();

        var connectionString = configuration.GetConnectionString("Primary");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddScoped<ILocalAccountBySubjectQuery, UnconfiguredLocalAccountBySubjectQuery>();
            return services;
        }

        services.AddDbContext<IdentityDbContext>(options =>
            options.UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(IdentityModuleMigrations).Assembly.GetName().Name)));

        services.AddScoped<ILocalAccountBySubjectQuery, LocalAccountBySubjectQuery>();
        services.AddScoped<IContractorInvitationGracePolicy, ConfiguredContractorInvitationGracePolicy>();
        services.AddScoped<IRoleDefinitionByCodeQuery, RoleDefinitionByCodeQuery>();
        services.AddScoped<IContractorInvitationStore, EfContractorInvitationStore>();
        services.AddScoped<IContractorInvitationService, ContractorInvitationService>();
        services.AddScoped<IUserAccountDeactivationStore, EfUserAccountDeactivationStore>();
        services.AddScoped<IAccountDeactivationService, AccountDeactivationService>();
        AddKeycloakAdmin(services, configuration);
        return services;
    }

    private static void AddKeycloakAdmin(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(KeycloakAdminOptions.SectionName);
        var enabled = bool.TryParse(section["Enabled"], out var parsed) && parsed;
        if (!enabled || string.IsNullOrWhiteSpace(section["BaseUrl"]))
        {
            services.AddSingleton<IKeycloakSessionRevoker, NoOpKeycloakSessionRevoker>();
            services.AddSingleton<IKeycloakMfaMarker, DisabledKeycloakMfaMarker>();
        }
        else
        {
            AddKeycloakAdminHttpClient<IKeycloakSessionRevoker, KeycloakAdminSessionRevoker>(services);
            AddKeycloakAdminHttpClient<IKeycloakMfaMarker, KeycloakAdminMfaMarker>(services);
        }

        services.AddScoped<IMfaEnrollmentSync, KeycloakMfaEnrollmentSync>();
    }

    private static void AddKeycloakAdminHttpClient<TClient, TImplementation>(IServiceCollection services)
        where TClient : class
        where TImplementation : class, TClient
    {
        services.AddHttpClient<TClient, TImplementation>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(10);
                client.MaxResponseContentBufferSize = 1024 * 1024;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.None,
            });
    }
}