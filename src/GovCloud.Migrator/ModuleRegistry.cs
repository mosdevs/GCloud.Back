using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.Modules.Coding.Infrastructure.Persistence;
using GovCloud.Modules.Identity.Infrastructure.Persistence;
using GovCloud.SharedKernel.Persistence;

namespace GovCloud.Migrator;

public static class ModuleRegistry
{
    public static IReadOnlyList<IModuleMigrations> All { get; } =
    [
        new IdentityModuleMigrations(),
        new AuditModuleMigrations(),
        new CodingModuleMigrations(),
    ];
}
