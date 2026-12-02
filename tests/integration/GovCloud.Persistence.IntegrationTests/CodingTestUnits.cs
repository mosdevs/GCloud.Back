using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Coding.Infrastructure.Persistence;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Persistence.IntegrationTests;

internal static class CodingTestUnits
{
    internal static Guid UnitId { get; private set; }

    internal static async Task SeedAsync(string connectionString)
    {
        await using var db = new CodingDbContext(new DbContextOptionsBuilder<CodingDbContext>().UseNpgsql(connectionString).Options);
        var unit = ObsUnit.Create(new SystemClock(), Guid.NewGuid(), "TEST-ONLY-OBS", "واحد آزمون", null).Value;
        db.ObsUnits.Add(unit);
        await db.SaveChangesAsync();
        UnitId = unit.Id;
    }
}
