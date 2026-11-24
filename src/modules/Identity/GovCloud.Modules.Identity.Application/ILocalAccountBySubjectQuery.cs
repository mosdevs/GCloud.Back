namespace GovCloud.Modules.Identity.Application;

public interface ILocalAccountBySubjectQuery
{
    Task<LocalAccountLookup> FindAsync(string keycloakSubjectId, CancellationToken cancellationToken);
}
