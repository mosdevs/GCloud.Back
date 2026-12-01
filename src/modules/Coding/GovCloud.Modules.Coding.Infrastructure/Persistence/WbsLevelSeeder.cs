using GovCloud.Modules.Coding.Domain;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Modules.Coding.Infrastructure.Persistence;

public static class WbsLevelSeeder
{
    public static readonly Guid SeedActorId = Guid.Parse("019a0800-0000-7000-8000-0000000000aa");

    public static async Task EnsureDefaultsAsync(
        CodingDbContext context,
        IClock clock,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(clock);

        var existingCodes = await context.WbsLevels
            .AsNoTracking()
            .Select(level => level.BusinessCode)
            .ToListAsync(cancellationToken);

        var existing = existingCodes.ToHashSet(StringComparer.Ordinal);
        var defaults = WbsLevelCatalog.CreateDefaults(clock, SeedActorId);
        if (defaults.IsFailure)
        {
            throw new InvalidOperationException(defaults.Error.ToString());
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        foreach (var level in defaults.Value)
        {
            if (existing.Contains(level.BusinessCode))
            {
                continue;
            }

            context.WbsLevels.Add(level);
            // Parent references are guarded in the database. Seed the catalog in
            // its declared parent-first order, while keeping the seed atomic.
            await context.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
