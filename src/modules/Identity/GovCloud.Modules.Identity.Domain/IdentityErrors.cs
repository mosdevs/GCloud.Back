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

    public const string MachineRoleRequiredCode = "identity.machine_role_required";
    public const string MachineRoleForbiddenCode = "identity.machine_role_forbidden";
    public const string MachineSubprojectSpanCode = "identity.machine_subproject_span";
    public const string MfaMarkerUnavailableCode = "identity.mfa_marker_unavailable";
    public const string MfaMarkerFailedCode = "identity.mfa_marker_failed";
    public const string MfaSubjectInvalidCode = "identity.mfa_subject_invalid";
    public const string MfaUserAbsentCode = "identity.mfa_user_absent";
    public const string PermissionCodeInvalidCode = "identity.permission_code_invalid";
    public const string DelegationSamePartyCode = "identity.delegation_same_party";
    public const string DelegationReasonInvalidCode = "identity.delegation_reason_invalid";
    public const string AdditionalAccessReasonInvalidCode = "identity.additional_access_reason_invalid";
    public const string AuditorMissionReasonInvalidCode = "identity.auditor_mission_reason_invalid";
    public const string DirectorySyncDisabledCode = "identity.directory_sync_disabled";
    public const string DirectorySyncUnavailableCode = "identity.directory_sync_unavailable";
    public const string ContractEndedIncompleteCode = "identity.contract_ended_incomplete";
    public const string SessionRevocationPendingCode = "identity.session_revocation_pending";

    public static Error SessionRevocationPending() =>
        new(SessionRevocationPendingCode, "حساب غیرفعال شد؛ ابطال نشست در صف تلاش مجدد است.");

    public static Error MachineRoleRequired() =>
        new(MachineRoleRequiredCode, "حساب سامانه‌ای فقط نقش حساب سامانه‌ای می‌گیرد.");

    public static Error MachineRoleForbidden() =>
        new(MachineRoleForbiddenCode, "نقش حساب سامانه‌ای برای حساب انسانی مجاز نیست.");

    public static Error MachineSubprojectSpan() =>
        new(MachineSubprojectSpanCode, "حساب سامانه‌ای نمی‌تواند بیش از یک زیرپروژه در یک تخصیص داشته باشد.");

    public static Error MfaMarkerUnavailable() =>
        new(MfaMarkerUnavailableCode, "نشان عامل دوم Keycloak در دسترس نیست.");

    public static Error MfaMarkerFailed() =>
        new(MfaMarkerFailedCode, "ثبت نشان عامل دوم در Keycloak ناموفق بود.");

    public static Error MfaSubjectInvalid() =>
        new(MfaSubjectInvalidCode, "شناسه موضوع Keycloak برای نشان عامل دوم معتبر نیست.");

    public static Error MfaUserAbsent() =>
        new(MfaUserAbsentCode, "کاربر Keycloak برای نشان عامل دوم پیدا نشد.");

    public static Error PermissionCodeInvalid() =>
        new(
            PermissionCodeInvalidCode,
            "کد مجوز نامعتبر است؛ باید با حرف کوچک و بخش‌های جدا شده با نقطه باشد و حداکثر ۱۰۰ نویسه داشته باشد.");

    public static Error DelegationSameParty() =>
        new(DelegationSamePartyCode, "تفویض‌دهنده و تفویض‌گیرنده نمی‌توانند یک نفر باشند.");

    public static Error DelegationReasonInvalid() =>
        new(DelegationReasonInvalidCode, "دلیل تفویض نامعتبر یا بیش از حد مجاز طولانی است.");

    public static Error AdditionalAccessReasonInvalid() =>
        new(AdditionalAccessReasonInvalidCode, "دلیل دسترسی اضافه نامعتبر یا بیش از حد مجاز طولانی است.");

    public static Error AuditorMissionReasonInvalid() =>
        new(AuditorMissionReasonInvalidCode, "دلیل مأموریت ممیز نامعتبر یا بیش از حد مجاز طولانی است.");

    public static Error DirectorySyncDisabled() =>
        new(
            DirectorySyncDisabledCode,
            "همگام‌سازی دایرکتوری خاموش است؛ یکپارچگی LDAP موکول است.");

    public static Error DirectorySyncUnavailable() =>
        new(
            DirectorySyncUnavailableCode,
            "درگاه همگام‌سازی دایرکتوری آماده است ولی پیاده‌سازی LDAP هنوز فعال نشده است.");

    public static Error ContractEndedIncomplete() =>
        new(
            ContractEndedIncompleteCode,
            "بستن دسترسی پیمانکار این قرارداد کامل نشد.");
}
