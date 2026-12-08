using System.Net;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Infrastructure.DirectorySync;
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

        services.AddOptions<LdapIntegrationOptions>()
            .Bind(configuration.GetSection(LdapIntegrationOptions.SectionName));
        AddDirectorySync(services, configuration);

        // Pure evaluator of the request's trusted DB policy snapshot. Missing store/policy grants nothing.
        services.AddSingleton<IAuthorizationDecision, AuthorizationDecisionService>();
        services.AddSingleton<ConfidentialViewAccess>();
        services.AddSingleton<LoginAudit>();

        var connectionString = configuration.GetConnectionString("Primary");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddScoped<ILocalAccountBySubjectQuery, UnconfiguredLocalAccountBySubjectQuery>();
            services.AddScoped<IRaciRoleCatalog, UnconfiguredRaciRoleCatalog>();
            return services;
        }

        services.AddDbContext<IdentityDbContext>(options =>
            options.UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(IdentityModuleMigrations).Assembly.GetName().Name)));

        services.AddScoped<ILocalAccountBySubjectQuery, LocalAccountBySubjectQuery>();
        services.AddScoped<IContractorInvitationGracePolicy, ConfiguredContractorInvitationGracePolicy>();
        services.AddScoped<IRoleDefinitionByCodeQuery, RoleDefinitionByCodeQuery>();
        services.AddScoped<IRaciRoleCatalog, RaciRoleCatalog>();
        services.AddScoped<IIdentityPolicyService, EfIdentityPolicyService>();
        services.AddIdentityAccountLifecycle();
        services.AddScoped(provider => new NpgsqlSingleSessionRevocation(connectionString, provider.GetRequiredService<IIdentityProviderAccounts>(), provider.GetRequiredService<GovCloud.Modules.Audit.Contracts.IAuditEventWriter>(), provider.GetRequiredService<GovCloud.SharedKernel.Time.IClock>()));
        services.AddScoped<IContractorInvitationStore, EfContractorInvitationStore>();
        services.AddScoped<IContractorInvitationService, ContractorInvitationService>();
        services.AddScoped<IUserAccountDeactivationStore, EfUserAccountDeactivationStore>();
        services.AddScoped<IAccountDeactivationService, AccountDeactivationService>();
        services.AddScoped<IContractEndedQuery, EfContractEndedQuery>();
        services.AddScoped<IContractEndedHandler, ContractEndedHandler>();
        services.AddScoped<IKeycloakRevocationQueue>(_ => new NpgsqlKeycloakRevocationQueue(connectionString));
        services.AddScoped<KeycloakRevocationProcessor>();
        services.AddScoped<IKeycloakSecurityEventInbox>(provider => new NpgsqlKeycloakSecurityEventInbox(
            connectionString,
            provider.GetRequiredService<IOptions<KeycloakAdminOptions>>().Value.Realm.Trim(),
            provider.GetRequiredService<GovCloud.Modules.Audit.Contracts.IAuditEventWriter>()));
        services.AddScoped<KeycloakSecurityEventImporter>();
        services.AddHostedService<IdentitySecurityWorker>();
        AddKeycloakAdmin(services, configuration);
        return services;
    }

    private static void AddDirectorySync(IServiceCollection services, IConfiguration configuration)
    {
        var ldapEnabled = configuration.GetValue($"{LdapIntegrationOptions.SectionName}:Ldap", false);
        if (ldapEnabled)
        {
            // Real LDAP adapter is deferred (USR-05). Never fake a successful sync.
            services.AddSingleton<IDirectorySync, UnimplementedDirectorySync>();
        }
        else
        {
            services.AddSingleton<IDirectorySync, NoOpDirectorySync>();
        }
    }

    private static void AddKeycloakAdmin(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(KeycloakAdminOptions.SectionName);
        var enabled = bool.TryParse(section["Enabled"], out var parsed) && parsed;
        if (!enabled || string.IsNullOrWhiteSpace(section["BaseUrl"]))
        {
            services.AddSingleton<IKeycloakSessionRevoker, UnavailableKeycloakSessionRevoker>();
            services.AddSingleton<IKeycloakMfaMarker, DisabledKeycloakMfaMarker>();
        }
        else
        {
            AddKeycloakAdminHttpClient<IKeycloakSessionRevoker, KeycloakAdminSessionRevoker>(services);
            AddKeycloakAdminHttpClient<IKeycloakMfaMarker, KeycloakAdminMfaMarker>(services);
        }

        services.AddScoped<IMfaEnrollmentSync, KeycloakMfaEnrollmentSync>();
        AddKeycloakAdminHttpClient<IKeycloakSecurityEventSource, KeycloakAdminSecurityEventSource>(services);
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
