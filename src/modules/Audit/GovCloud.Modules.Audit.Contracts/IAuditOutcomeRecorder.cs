using System.Data.Common;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Audit.Contracts;

/// <summary>
/// Typed mandatory-event appends that always enlist in the caller's business transaction.
/// Workflow approve/return live here until the Workflow module exists (P091).
/// Change and export have no production callers in P071.
/// </summary>
public interface IAuditOutcomeRecorder
{
    Task<Result<AuditEventReceipt>> ApproveAsync(
        AuditEventDraft draft,
        DbTransaction transaction,
        CancellationToken cancellationToken = default);

    Task<Result<AuditEventReceipt>> ReturnAsync(
        AuditEventDraft draft,
        DbTransaction transaction,
        CancellationToken cancellationToken = default);

    Task<Result<AuditEventReceipt>> ChangeAsync(
        AuditEventDraft draft,
        DbTransaction transaction,
        CancellationToken cancellationToken = default);

    Task<Result<AuditEventReceipt>> ExportAsync(
        AuditEventDraft draft,
        DbTransaction transaction,
        CancellationToken cancellationToken = default);

    Task<Result<AuditEventReceipt>> AccessChangeAsync(
        AuditEventDraft draft,
        DbTransaction transaction,
        CancellationToken cancellationToken = default);
}
