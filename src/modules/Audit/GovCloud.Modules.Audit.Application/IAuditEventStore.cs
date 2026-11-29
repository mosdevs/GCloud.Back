using System.Data.Common;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Domain;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Audit.Application;

public interface IAuditEventStore
{
    Task<Result<AuditEventReceipt>> AppendAsync(AuditEventBody body, CancellationToken cancellationToken);

    Task<Result<AuditEventReceipt>> AppendAsync(
        AuditEventBody body,
        DbTransaction transaction,
        CancellationToken cancellationToken);
}
