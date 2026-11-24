using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Identity.Domain;

public static class IdentityErrors
{
    public const string DuplicateKeycloakSubjectCode = "identity.duplicate_keycloak_subject";
    public const string InvalidScopeKindForRoleCode = "identity.invalid_scope_kind_for_role";
    public const string ProgramScopeRequiredCode = "identity.program_scope_required";
    public const string DuplicateRoleAssignmentCode = "identity.duplicate_role_assignment";
    public const string AccountDisabledCode = "identity.account_disabled";
    public const string ScopePolicyInvalidCode = "identity.scope_policy_invalid";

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

    public static Error ScopePolicyInvalid() =>
        new(
            ScopePolicyInvalidCode,
            "سیاست محدوده نقش نامعتبر است؛ نقش ستاره‌دار فقط زیرپروژه/قرارداد و نقش بدون ستاره فقط برنامه است.");
}
