using GovCloud.Modules.Audit.Contracts;

namespace GovCloud.Modules.Audit.Application;

public sealed class UnconfiguredAuditLogReader : IAuditLogReader
{
    public Task<IReadOnlyList<AuditLogEntry>> ReadAsync(AuditLogQuery query, AuditLogAccess access, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("پایگاه داده ممیزی پیکربندی نشده است.");
}
