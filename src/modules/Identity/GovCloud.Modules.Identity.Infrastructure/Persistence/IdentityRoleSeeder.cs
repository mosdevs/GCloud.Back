using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

public static class IdentityRoleSeeder
{
    public static readonly Guid SeedActorId = Guid.Parse("019a0000-0000-7000-8000-000000000001");

    public static async Task EnsureDefaultsAsync(
        IdentityDbContext context,
        IClock clock,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(clock);

        var existingCodes = await context.RoleDefinitions
            .AsNoTracking()
            .Select(role => role.BusinessCode)
            .ToListAsync(cancellationToken);

        var existing = existingCodes.ToHashSet(StringComparer.Ordinal);
        var catalog = RoleCatalog.CreateDefaults(clock, SeedActorId);
        if (catalog.IsFailure)
        {
            throw new InvalidOperationException(catalog.Error.ToString());
        }

        var added = false;
        foreach (var role in catalog.Value)
        {
            if (existing.Contains(role.Code))
            {
                continue;
            }

            context.RoleDefinitions.Add(role);
            added = true;
        }

        if (added)
        {
            await context.SaveChangesAsync(cancellationToken);
        }
    }
}
