using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Audit.Domain;

public static class AuditErrors
{
    public const string RequiredFieldCode = "audit.required_field";
    public const string InvalidFieldCode = "audit.invalid_field";
    public const string SensitiveSummaryCode = "audit.sensitive_summary";
    public const string FinancialSummaryCode = "audit.financial_summary";
    public const string ClosedDayCode = "audit.closed_day";
    public const string OccurredAtOutOfRangeCode = "audit.occurred_at_out_of_range";
    public const string NotConfiguredCode = "audit.not_configured";
    public const string ChainBrokenCode = "audit.chain_broken";
    public const string HashMismatchCode = "audit.hash_mismatch";
    public const string DayRegressionCode = "audit.day_regression";
    public const string GenesisMissingCode = "audit.genesis_missing";
    public const string InvalidRangeCode = "audit.invalid_range";

    public static Error RequiredField(string fieldName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldName);
        return new Error(RequiredFieldCode, $"فیلد «{fieldName}» الزامی است.");
    }

    public static Error InvalidField(string fieldName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldName);
        return new Error(InvalidFieldCode, $"فیلد «{fieldName}» معتبر نیست.");
    }

    public static Error SensitiveSummary() =>
        new(SensitiveSummaryCode, "خلاصه تغییر نباید رمز، توکن یا متن سند را در خود داشته باشد.");

    public static Error FinancialSummary() =>
        new(FinancialSummaryCode, "فیلد مالی فقط با علامت تغییر و مجوز ثبت می‌شود، نه مقدار.");

    public static Error ClosedDay() =>
        new(ClosedDayCode, "روز UTC این رویداد قبل از آخرین روز زنجیره است و درج آن پیوند بین‌روزی را می‌شکند.");

    public static Error OccurredAtOutOfRange() =>
        new(OccurredAtOutOfRangeCode, "زمان رویداد ممیزی بیرون از بازه مجاز پارتیشن است.");

    public static Error NotConfigured() =>
        new(NotConfiguredCode, "ممیزی پیکربندی نشده است.");

    public static Error ChainBroken() =>
        new(ChainBrokenCode, "پیوند درهم ممیزی گسسته است.");

    public static Error HashMismatch() =>
        new(HashMismatchCode, "درهم رکورد ممیزی با محتوای آن نمی‌خواند.");

    public static Error DayRegression() =>
        new(DayRegressionCode, "ترتیب روزهای UTC در زنجیره ممیزی برگشته است.");

    public static Error GenesisMissing() =>
        new(GenesisMissingCode, "اولین رکورد زنجیره به درهم آغازین وصل نیست.");

    public static Error InvalidRange() =>
        new(InvalidRangeCode, "بازه تاریخ وارسی زنجیره ممیزی معتبر نیست.");
}
