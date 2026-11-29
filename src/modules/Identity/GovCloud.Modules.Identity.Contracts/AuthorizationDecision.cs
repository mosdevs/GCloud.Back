namespace GovCloud.Modules.Identity.Contracts;

/// <summary>
/// Allow or deny from <see cref="IAuthorizationDecision"/>. Deny carries a stable code and a Persian message.
/// </summary>
public sealed record AuthorizationDecision(bool IsAllowed, string? Code, string? Message)
{
    public static AuthorizationDecision Allow { get; } = new(true, null, null);

    public static AuthorizationDecision SubjectMissing { get; } = new(
        false,
        AuthorizationDenialCodes.SubjectMissing,
        "کاربر برای این تصمیم دسترسی مشخص نیست.");

    public static AuthorizationDecision SubjectInactive { get; } = new(
        false,
        AuthorizationDenialCodes.SubjectInactive,
        "حساب کاربری فعال نیست و دسترسی داده نمی‌شود.");

    public static AuthorizationDecision Denied { get; } = new(
        false,
        AuthorizationDenialCodes.Denied,
        "این کنش روی منبع داده‌شده مجاز نیست.");

    public static AuthorizationDecision ConfidentialExportDenied { get; } = new(
        false,
        AuthorizationDenialCodes.ConfidentialExportDenied,
        "خروجی داده محرمانه مجوز جدا دارد.");
}
