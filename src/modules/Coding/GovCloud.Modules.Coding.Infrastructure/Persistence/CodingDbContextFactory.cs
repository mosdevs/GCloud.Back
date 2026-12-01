using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace GovCloud.Modules.Coding.Infrastructure.Persistence;

public sealed class CodingDbContextFactory : IDesignTimeDbContextFactory<CodingDbContext>
{
    public CodingDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<CodingDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Migrator")
            ?? "Host=127.0.0.1;Port=5432;Database=govcloud;Username=govcloud_migrator;Password=local";
        optionsBuilder.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsAssembly(typeof(CodingModuleMigrations).Assembly.GetName().Name));
        return new CodingDbContext(optionsBuilder.Options);
    }
}
