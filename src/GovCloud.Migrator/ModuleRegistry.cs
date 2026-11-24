using GovCloud.SharedKernel.Persistence;

namespace GovCloud.Migrator;

public static class ModuleRegistry
{
    public static IReadOnlyList<IModuleMigrations> All { get; } = [];
}