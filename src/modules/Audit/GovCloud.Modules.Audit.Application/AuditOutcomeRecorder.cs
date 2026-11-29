using System.Data.Common;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Audit.Application;

public sealed class AuditOutcomeRecorder(IAuditEventWriter writer) : IAuditOutcomeRecorder
{
    public Task<Result<AuditEventReceipt>> ApproveAsync(
        AuditEventDraft draft,
        DbTransaction transaction,
        CancellationToken cancellationToken = default) =>
        AppendWithActionAsync(draft, AuditActions.Approve, transaction, cancellationToken);

    public Task<Result<AuditEventReceipt>> ReturnAsync(
        AuditEventDraft draft,
        DbTransaction transaction,
        CancellationToken cancellationToken = default) =>
        AppendWithActionAsync(draft, AuditActions.Return, transaction, cancellationToken);

    public Task<Result<AuditEventReceipt>> ChangeAsync(
        AuditEventDraft draft,
        DbTransaction transaction,
        CancellationToken cancellationToken = default) =>
        AppendWithActionAsync(draft, AuditActions.Change, transaction, cancellationToken);

    public Task<Result<AuditEventReceipt>> ExportAsync(
        AuditEventDraft draft,
        DbTransaction transaction,
        CancellationToken cancellationToken = default) =>
        AppendWithActionAsync(draft, AuditActions.Export, transaction, cancellationToken);

    public Task<Result<AuditEventReceipt>> AccessChangeAsync(
        AuditEventDraft draft,
        DbTransaction transaction,
        CancellationToken cancellationToken = default) =>
        AppendWithActionAsync(draft, AuditActions.AccessChange, transaction, cancellationToken);

    private Task<Result<AuditEventReceipt>> AppendWithActionAsync(
        AuditEventDraft draft,
        string action,
        DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(transaction);
        var forced = draft with { Action = action };
        return writer.AppendAsync(forced, transaction, cancellationToken);
    }
}
