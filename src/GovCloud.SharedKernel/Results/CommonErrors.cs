namespace GovCloud.SharedKernel.Results;

/// <summary>
/// Shared expected-error catalog. Codes stay stable; only Persian sentences are shown to users.
/// </summary>
public static class CommonErrors
{
    public const string RequiredFieldCode = "common.required_field";
    public const string InvalidDigitCode = "common.invalid_digit";
    public const string InvertedDateRangeCode = "common.inverted_date_range";

    public static Error RequiredField(string fieldName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldName);
        return new Error(RequiredFieldCode, $"فیلد «{fieldName}» الزامی است.");
    }

    public static Error InvalidDigit() =>
        new(InvalidDigitCode, "رقم واردشده معتبر نیست.");

    public static Error InvertedDateRange() =>
        new(InvertedDateRangeCode, "بازه تاریخ نامعتبر است؛ تاریخ پایان باید بعد از تاریخ شروع باشد.");
}
