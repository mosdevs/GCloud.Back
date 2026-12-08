using GovCloud.Modules.Audit.Contracts;

namespace GovCloud.Modules.Audit.Application;

public interface IAuditLogReader
{
    Task<IReadOnlyList<AuditLogEntry>> ReadAsync(
        AuditLogQuery query, AuditLogAccess access, CancellationToken cancellationToken = default);
}
