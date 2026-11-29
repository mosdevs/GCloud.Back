namespace GovCloud.Modules.Audit.Infrastructure.Persistence;

/// <summary>
/// Transaction-scoped advisory lock classes. The chain class serializes hash-tip updates.
/// The partition class is used only inside <c>audit.ensure_month_partition</c> when a month is missing.
/// </summary>
public static class AuditAdvisoryLocks
{
    public const int ChainClassId = 872034001;

    public const int ChainObjectId = 1;

    public const int PartitionClassId = 872034002;
}
