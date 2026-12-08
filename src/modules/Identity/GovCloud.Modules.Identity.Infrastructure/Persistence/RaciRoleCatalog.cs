using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

public sealed class RaciRoleCatalog(IdentityDbContext db) : IRaciRoleCatalog
{
    public async Task<IReadOnlySet<string>> GetKnownCodesAsync(CancellationToken cancellationToken = default)
    {
        var codes = await db.RoleDefinitions
            .Where(role => role.IsActive && role.BusinessCode != WellKnownRoleCodes.MachineAccount
                && role.BusinessCode != WellKnownRoleCodes.SystemAdministrator
                && role.BusinessCode != WellKnownRoleCodes.Auditor)
            .Select(role => role.BusinessCode)
            .ToArrayAsync(cancellationToken);
        return codes.ToHashSet(StringComparer.Ordinal);
    }
}
