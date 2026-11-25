using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Identity.Domain;

public static class IdentityErrors
{
    public const string DuplicateKeycloakSubjectCode = "identity.duplicate_keycloak_subject";
    public const string InvalidScopeKindForRoleCode = "identity.invalid_scope_kind_for_role";
    public const string ProgramScopeRequiredCode = "identity.program_scope_required";
    public const string DuplicateRoleAssignmentCode = "identity.duplicate_role_assignment";
    public const string AccountDisabledCode = "identity.account_disabled";
    public const string AccountNotFoundCode = "identity.account_not_found";
    public const string DeactivationReasonInvalidCode = "identity.deactivation_reason_invalid";
    public const string ScopePolicyInvalidCode = "identity.scope_policy_invalid";
    public const string InvitationExpiredCode = "identity.invitation_expired";
    public const string InvitationAlreadyExpiredCode = "identity.invitation_already_expired";
    public const string InvitationAlreadyUsedCode = "identity.invitation_already_used";
    public const string InvitationRevokedCode = "identity.invitation_revoked";
    public const string InvitationNotPendingCode = "identity.invitation_not_pending";
    public const string InvitationNotFoundCode = "identity.invitation_not_found";
    public const string InvitationGraceInvalidCode = "identity.invitation_grace_invalid";
    public const string InvitationExpiryInvalidCode = "identity.invitation_expiry_invalid";
    public const string InvitationLetterDuplicateCode = "identity.invitation_letter_duplicate";
    public const string InvitationPendingDuplicateCode = "identity.invitation_pending_duplicate";
    public const string ContractorRoleMissingCode = "identity.contractor_role_missing";
    public const string InvitationRoleInvalidCode = "identity.invitation_role_invalid";
    public const string InvitationFieldInvalidCode = "identity.invitation_field_invalid";

    public static Error DuplicateKeycloakSubject() =>
        new(DuplicateKeycloakSubjectCode, "شناسه موضوع Keycloak تکراری است.");

    public static Error InvalidScopeKindForRole() =>
        new(
            InvalidScopeKindForRoleCode,
            "نوع محدوده با تعریف نقش سازگار نیست؛ نقش ستاره‌دار فقط زیرپروژه یا قرارداد و نقش بدون ستاره فقط برنامه است.");

    public static Error ProgramScopeRequired() =>
        new(
            ProgramScopeRequiredCode,
            "نقش برنامه‌ای بدون شناسه محدوده ساخته نمی‌شود؛ مجموعه خالی به‌معنای همه داده‌ها نیست.");

    public static Error DuplicateRoleAssignment() =>
        new(DuplicateRoleAssignmentCode, "همین نقش قبلاً به کاربر اختصاص داده شده است.");

    public static Error AccountDisabled() =>
        new(AccountDisabledCode, "حساب کاربری غیرفعال است.");

    public static Error AccountNotFound() =>
        new(AccountNotFoundCode, "حساب کاربری پیدا نشد.");

    public static Error DeactivationReasonInvalid() =>
        new(DeactivationReasonInvalidCode, "دلیل غیرفعال‌سازی بیش از حد مجاز طولانی است.");

    public static Error ScopePolicyInvalid() =>
        new(
            ScopePolicyInvalidCode,
            "سیاست محدوده نقش نامعتبر است؛ نقش ستاره‌دار فقط زیرپروژه/قرارداد و نقش بدون ستاره فقط برنامه است.");

    public static Error InvitationExpired() =>
        new(InvitationExpiredCode, "دعوت منقضی شده است و ورود ساخته نمی‌شود.");

    public static Error InvitationAlreadyExpired() =>
        new(
            InvitationAlreadyExpiredCode,
            "با پایان قرارداد و مهلت پس از آن، این دعوت قابل صدور نیست.");

    public static Error InvitationAlreadyUsed() =>
        new(InvitationAlreadyUsedCode, "این دعوت قبلاً مصرف شده است.");

    public static Error InvitationRevoked() =>
        new(InvitationRevokedCode, "این دعوت ابطال شده است.");

    public static Error InvitationNotPending() =>
        new(InvitationNotPendingCode, "فقط دعوتِ در انتظار قابل ابطال است.");

    public static Error InvitationNotFound() =>
        new(InvitationNotFoundCode, "دعوت معتبر نیست.");

    public static Error InvitationGraceInvalid() =>
        new(
            InvitationGraceInvalidCode,
            "مهلت پس از پایان قرارداد باید بین صفر و سقف مجاز باشد.");

    public static Error InvitationExpiryInvalid() =>
        new(InvitationExpiryInvalidCode, "تاریخ انقضای دعوت خارج از بازه قابل ذخیره است.");

    public static Error InvitationLetterDuplicate() =>
        new(InvitationLetterDuplicateCode, "برای این قرارداد با همین شماره نامه دعوت ثبت شده است.");

    public static Error InvitationPendingDuplicate() =>
        new(
            InvitationPendingDuplicateCode,
            "برای این پیمانکار روی این قرارداد یک دعوت باز وجود دارد.");

    public static Error ContractorRoleMissing() =>
        new(ContractorRoleMissingCode, "نقش کاربر پیمانکار در فهرست نقش‌ها موجود نیست.");

    public static Error InvitationRoleInvalid() =>
        new(
            InvitationRoleInvalidCode,
            "پذیرش دعوت فقط با نقش کاربر پیمانکار در محدوده همان قرارداد مجاز است.");

    public static Error InvitationFieldInvalid(string fieldName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldName);
        return new Error(InvitationFieldInvalidCode, $"فیلد «{fieldName}» نامعتبر است.");
    }
}
