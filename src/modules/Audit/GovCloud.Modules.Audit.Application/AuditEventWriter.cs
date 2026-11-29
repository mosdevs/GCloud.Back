using System.Data.Common;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Domain;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Audit.Application;

public sealed class AuditEventWriter : IAuditEventWriter
{
    private readonly IAuditEventStore _store;
    private readonly IClock _clock;

    public AuditEventWriter(IAuditEventStore store, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(clock);
        _store = store;
        _clock = clock;
    }

    public async Task<Result<AuditEventReceipt>> AppendAsync(
        AuditEventDraft draft,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var body = AuditEventBody.Create(draft, _clock.UtcNow);
        if (body.IsFailure)
        {
            return Result.Failure<AuditEventReceipt>(body.Error);
        }

        return await _store.AppendAsync(body.Value, cancellationToken);
    }

    public async Task<Result<AuditEventReceipt>> AppendAsync(
        AuditEventDraft draft,
        DbTransaction transaction,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(transaction);
        var body = AuditEventBody.Create(draft, _clock.UtcNow);
        if (body.IsFailure)
        {
            return Result.Failure<AuditEventReceipt>(body.Error);
        }

        return await _store.AppendAsync(body.Value, transaction, cancellationToken);
    }
}
