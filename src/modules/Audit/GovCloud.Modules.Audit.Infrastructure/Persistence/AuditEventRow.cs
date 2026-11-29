using GovCloud.SharedKernel.Persistence;

namespace GovCloud.Modules.Audit.Infrastructure.Persistence;

[EntityDescription("رویداد ممیزی افزودنی")]
public sealed class AuditEventRow
{
    private AuditEventRow()
    {
    }

    [ColumnDescription("شناسه رویداد")]
    public Guid Id { get; private set; }

    [ColumnDescription("زمان رویداد")]
    public GovCloud.SharedKernel.Time.Instant OccurredAt { get; private set; }

    [ColumnDescription("ترتیب زنجیره درهم")]
    public long ChainSequence { get; private set; }

    [ColumnDescription("فاعل")]
    public Guid ActorId { get; private set; }

    [ColumnDescription("نقش فعال")]
    public string ActiveRole { get; private set; } = string.Empty;

    [ColumnDescription("کنش")]
    public string Action { get; private set; } = string.Empty;

    [ColumnDescription("نوع موجودیت")]
    public string EntityType { get; private set; } = string.Empty;

    [ColumnDescription("شناسه موجودیت")]
    public Guid? EntityId { get; private set; }

    [ColumnDescription("زیرپروژه")]
    public Guid? SubprojectId { get; private set; }

    [ColumnDescription("سطح طبقه‌بندی")]
    public string ClassificationCode { get; private set; } = string.Empty;

    [ColumnDescription("نشانی IP")]
    public string? ClientIp { get; private set; }

    [ColumnDescription("شناسه ردیابی")]
    public string? TraceId { get; private set; }

    [ColumnDescription("خلاصه تغییر")]
    public string ChangeSummary { get; private set; } = string.Empty;

    [ColumnDescription("درهم رکورد قبلی")]
    public byte[] PreviousHash { get; private set; } = [];

    [ColumnDescription("درهم این رکورد")]
    public byte[] RecordHash { get; private set; } = [];
}
