namespace GovCloud.SharedKernel.Classification;

/// <summary>
/// Canonical ACC-03 names. Later product fields are added here and nowhere else.
/// Responses omit the values. They do not send them and hide the control in the UI.
/// Log redaction of these names is P063.
/// </summary>
public static class SensitiveFinancialFields
{
    public const string ContractAmount = "contract.amount";

    public const string PaymentAmount = "payment.amount";

    public const string GuaranteeAmount = "guarantee.amount";

    public static IReadOnlyList<string> Names { get; } =
    [
        ContractAmount,
        PaymentAmount,
        GuaranteeAmount,
    ];
}
