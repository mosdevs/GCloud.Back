using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace GovCloud.SharedKernel.Persistence.Rls;

public static class RlsSessionDatabaseExtensions
{
    /// <summary>
    /// Applies <paramref name="session"/> on the context's current transaction.
    /// Later commands on that same transaction see the settings. Commit and rollback clear them.
    /// </summary>
    public static Task ApplyRlsSessionAsync(
        this DatabaseFacade database,
        RlsSessionContext session,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(session);

        var current = database.CurrentTransaction
            ?? throw new InvalidOperationException(
                "RLS session settings are transaction-local. Begin a transaction before applying them.");

        return ApplyOnCurrentTransactionAsync(database, current, session, cancellationToken);
    }

    private static async Task ApplyOnCurrentTransactionAsync(
        DatabaseFacade database,
        IDbContextTransaction current,
        RlsSessionContext session,
        CancellationToken cancellationToken)
    {
        var connection = database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await RlsSessionApplicator.Instance.ApplyAsync(
            connection,
            current.GetDbTransaction(),
            session,
            cancellationToken);
    }
}
