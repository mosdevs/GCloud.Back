using System.Data.Common;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Domain;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Audit.Application;

/// <summary>
/// Fail-closed writer used when the runtime connection string is absent.
/// It never reports a successful append and never touches the caller's transaction.
/// </summary>
public sealed class UnconfiguredAuditEventStore : IAuditEventStore
{
    public Task<Result<AuditEventReceipt>> AppendAsync(AuditEventBody body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Failure<AuditEventReceipt>(AuditErrors.NotConfigured()));
    }

    public Task<Result<AuditEventReceipt>> AppendAsync(
        AuditEventBody body,
        DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(transaction);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Failure<AuditEventReceipt>(AuditErrors.NotConfigured()));
    }
}
