namespace GovCloud.SharedKernel.Classification;

/// <summary>Stored amounts for contract, payment, and guarantee. Names match <see cref="SensitiveFinancialFields"/>.</summary>
public sealed record FinancialAmounts(
    GovCloud.SharedKernel.Money.Money ContractAmount,
    GovCloud.SharedKernel.Money.Money PaymentAmount,
    GovCloud.SharedKernel.Money.Money GuaranteeAmount);

/// <summary>
/// Source row before redaction. Do not serialize this type on a response.
/// </summary>
public sealed record FinancialRecordSource(
    Guid Id,
    string Title,
    DataClassification Classification,
    FinancialAmounts Amounts);

/// <summary>
/// Response without ACC-03 amounts. The properties are absent, not null.
/// </summary>
public sealed record FinancialRecordDto(Guid Id, string Title, string ClassificationCode);

/// <summary>
/// Response that includes amounts. Use only after <c>record.view_financial</c> is allowed.
/// <see cref="ContractAmount"/> is <see cref="SensitiveFinancialFields.ContractAmount"/>,
/// <see cref="PaymentAmount"/> is <see cref="SensitiveFinancialFields.PaymentAmount"/>,
/// and <see cref="GuaranteeAmount"/> is <see cref="SensitiveFinancialFields.GuaranteeAmount"/>.
/// </summary>
public sealed record FinancialRecordWithAmountsDto(
    Guid Id,
    string Title,
    string ClassificationCode,
    decimal ContractAmount,
    decimal PaymentAmount,
    decimal GuaranteeAmount);

/// <summary>
/// Builds the response DTO. It does not decide permission; the authorization read path does.
/// </summary>
public static class FinancialFieldProjection
{
    public static FinancialRecordDto WithoutAmounts(FinancialRecordSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        RequireDefined(source);
        return new FinancialRecordDto(source.Id, source.Title, source.Classification.Code);
    }

    public static FinancialRecordWithAmountsDto WithAmounts(FinancialRecordSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        RequireDefined(source);
        return new FinancialRecordWithAmountsDto(
            source.Id,
            source.Title,
            source.Classification.Code,
            source.Amounts.ContractAmount.AmountInRials,
            source.Amounts.PaymentAmount.AmountInRials,
            source.Amounts.GuaranteeAmount.AmountInRials);
    }

    private static void RequireDefined(FinancialRecordSource source)
    {
        if (!source.Classification.IsDefined)
        {
            throw new ArgumentException("Classification is required.", nameof(source));
        }

        if (source.Id == Guid.Empty)
        {
            throw new ArgumentException("Record id is required.", nameof(source));
        }

        if (string.IsNullOrWhiteSpace(source.Title))
        {
            throw new ArgumentException("Title is required.", nameof(source));
        }
    }
}
