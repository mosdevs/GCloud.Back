using System.Data.Common;

namespace GovCloud.SharedKernel.Persistence.Rls;

/// <summary>
/// Writes <see cref="RlsSessionContext"/> with <c>set_config(..., true)</c> on an open transaction.
/// The third argument is local-to-transaction, which is the pooled-connection equivalent of <c>SET LOCAL</c>.
/// </summary>
public interface IRlsSessionApplicator
{
    Task ApplyAsync(
        DbConnection connection,
        DbTransaction transaction,
        RlsSessionContext session,
        CancellationToken cancellationToken = default);
}
