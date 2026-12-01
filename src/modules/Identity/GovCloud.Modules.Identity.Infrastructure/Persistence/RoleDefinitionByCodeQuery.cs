using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

internal sealed class RoleDefinitionByCodeQuery(IdentityDbContext db) : IRoleDefinitionByCodeQuery
{
    public Task<RoleDefinition?> FindAsync(string code, CancellationToken cancellationToken) =>
        db.RoleDefinitions
            .AsNoTracking()
            .SingleOrDefaultAsync(role => role.BusinessCode == code, cancellationToken);
}
