using System.Data.Common;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Audit.Contracts;

/// <summary>
/// Appends one audit event. The parameterless overload opens its own connection and
/// commits on success. The overload that takes <see cref="DbTransaction"/> enlists in
/// the caller's business transaction and never commits or rolls it back (P071).
/// Every append takes a transaction-scoped advisory lock on the chain tip, so parallel
/// callers are correct and serialized. The first event of a later UTC day stores the
/// previous day's chain tip as its previous hash. An earlier UTC day is rejected.
/// </summary>
public interface IAuditEventWriter
{
    Task<Result<AuditEventReceipt>> AppendAsync(
        AuditEventDraft draft,
        CancellationToken cancellationToken = default);

    Task<Result<AuditEventReceipt>> AppendAsync(
        AuditEventDraft draft,
        DbTransaction transaction,
        CancellationToken cancellationToken = default);
}
