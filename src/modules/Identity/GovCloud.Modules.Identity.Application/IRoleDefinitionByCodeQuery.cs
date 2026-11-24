using GovCloud.Modules.Identity.Domain;

namespace GovCloud.Modules.Identity.Application;

public interface IRoleDefinitionByCodeQuery
{
    Task<RoleDefinition?> FindAsync(string code, CancellationToken cancellationToken);
}
