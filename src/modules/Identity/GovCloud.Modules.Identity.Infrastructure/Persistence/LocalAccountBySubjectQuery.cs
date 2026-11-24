using System.Data.Common;
using GovCloud.Modules.Identity.Application;
using GovCloud.SharedKernel.Persistence.EntityFramework;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

internal sealed class LocalAccountBySubjectQuery(
    IdentityDbContext dbContext,
    ILogger<LocalAccountBySubjectQuery> logger) : ILocalAccountBySubjectQuery
{
    public async Task<LocalAccountLookup> FindAsync(string keycloakSubjectId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(keycloakSubjectId))
        {
            return LocalAccountLookup.Missing();
        }

        var subject = keycloakSubjectId.Trim();

        try
        {
            var account = await dbContext.UserAccounts
                .AsNoTracking()
                .IncludeDeleted()
                .Include(row => row.Assignments)
                .SingleOrDefaultAsync(
                    row => row.KeycloakSubjectId == subject,
                    cancellationToken);

            return LocalAccountLookupClassifier.Classify(account);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (InvalidOperationException exception)
        {
            // Duplicate KeycloakSubjectId violates the unique index contract; fail closed.
            logger.LogWarning(exception, "Local account lookup rejected because of an invalid store state.");
            return LocalAccountLookup.Unavailable();
        }
        catch (DbException exception)
        {
            logger.LogWarning(exception, "Local account lookup failed because the identity store is unavailable.");
            return LocalAccountLookup.Unavailable();
        }
    }
}
