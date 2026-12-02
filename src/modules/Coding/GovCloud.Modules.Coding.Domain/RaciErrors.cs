using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Coding.Domain;

public static class RaciErrors
{
    public static Error DecisionTypeInvalid() =>
        new("coding.raci_decision_type_invalid", "نوع تصمیم معتبر نیست؛ کد کوتاه با حروف کوچک انگلیسی، رقم، نقطه و زیرخط وارد کنید.");

    public static Error RolesInvalid() =>
        new("coding.raci_roles_invalid", "نقش‌های ماتریس مسئولیت معتبر نیستند؛ حداقل یک مسئول، حداکثر یک پاسخگو و نقش‌های بدون تکرار وارد کنید.");

    public static Error RoleUnknown() =>
        new("coding.raci_role_unknown", "یکی از نقش‌های انتخاب‌شده در فهرست نقش‌های کسب‌وکار مجاز وجود ندارد.");

    public static Error ActivityRequired() =>
        new("coding.raci_activity_required", "ماتریس فعالیت فقط به گره‌ای از سطح فعالیت متصل می‌شود؛ برای سایر گره‌ها نوع تصمیم را مشخص کنید.");

    public static Error NodeInactive() =>
        new("coding.raci_node_inactive", "گره یا سطح ساختار شکست غیرفعال است و مسئولیت آن قابل تغییر نیست.");
}
