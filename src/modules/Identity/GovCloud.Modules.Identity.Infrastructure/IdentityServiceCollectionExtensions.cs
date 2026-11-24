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
        return services;
    }
}