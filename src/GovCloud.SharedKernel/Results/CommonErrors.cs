namespace GovCloud.SharedKernel.Results;

/// <summary>
/// Shared expected-error catalog. Codes stay stable; only Persian sentences are shown to users.
/// </summary>
public static class CommonErrors
{
    public const string RequiredFieldCode = "common.required_field";
    public const string InvalidDigitCode = "common.invalid_digit";
    public const string InvertedDateRangeCode = "common.inverted_date_range";
    public const string PublishedFactImmutableCode = "common.published_fact_immutable";
    public const string CorrectionRequiresOpenPriorCode = "common.correction_requires_open_prior";
    public const string AlreadyDeletedCode = "common.already_deleted";
    public const string ConcurrencyConflictCode = "common.concurrency_conflict";

    public static Error RequiredField(string fieldName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldName);
        return new Error(RequiredFieldCode, $"فیلد «{fieldName}» الزامی است.");
    }

    public static Error InvalidDigit() =>
        new(InvalidDigitCode, "رقم واردشده معتبر نیست.");

    public static Error InvertedDateRange() =>
        new(InvertedDateRangeCode, "بازه تاریخ نامعتبر است؛ تاریخ پایان باید بعد از تاریخ شروع باشد.");

    public static Error PublishedFactImmutable() =>
        new(PublishedFactImmutableCode, "واقعیت منتشرشده پس از انتشار قابل ویرایش درجا نیست؛ فقط اصلاحیه مجاز است.");

    public static Error CorrectionRequiresOpenPrior() =>
        new(CorrectionRequiresOpenPriorCode, "اصلاحیه فقط وقتی مجاز است که ردیف قبلی منتشر و هنوز باز باشد.");

    public static Error AlreadyDeleted() =>
        new(AlreadyDeletedCode, "این رکورد قبلاً حذف منطقی شده است.");

    public static Error ConcurrencyConflict() =>
        new(ConcurrencyConflictCode, "تعارض همزمانی؛ داده توسط کاربر دیگری تغییر کرده است. صفحه را بازخوانی کنید.");
}
