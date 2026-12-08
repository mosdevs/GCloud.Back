using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Coding.Domain;

public static class CodingErrors
{
    public static Error ObsInvalid() => new("coding.obs_invalid", "کد، عنوان یا والد واحد سازمانی معتبر نیست.");
    public static Error ObsNotFound() => new("coding.obs_not_found", "واحد سازمانی فعال پیدا نشد.");
    public static Error ObsInUse() => new("coding.obs_in_use", "واحد سازمانی دارای زیرمجموعه یا گره مسئول است.");
    public static Error ObsDuplicateCode() => new("coding.obs_duplicate_code", "کد واحد سازمانی تکراری است.");
    public static Error ResponsibleUnitRequired() => new("coding.responsible_unit_required", "واحد مسئول گره الزامی است.");
    public const string LevelCodeInvalidCode = "coding.level_code_invalid";
    public const string LevelNotFoundCode = "coding.level_not_found";
    public const string LevelInactiveCode = "coding.level_inactive";
    public const string LevelDuplicateCodeCode = "coding.level_duplicate_code";
    public const string LevelDuplicateTitleCode = "coding.level_duplicate_title";
    public const string LevelSystemProtectedCode = "coding.level_system_protected";
    public const string LevelInUseCode = "coding.level_in_use";
    public const string ParentLevelInvalidCode = "coding.parent_level_invalid";
    public const string NodeNotFoundCode = "coding.node_not_found";
    public const string ParentNodeNotFoundCode = "coding.parent_node_not_found";
    public const string NodeDuplicateTitleCode = "coding.node_duplicate_title";
    public static Error NodeDuplicateTitle() => new(NodeDuplicateTitleCode, "عنوان گره در محدوده والد تکراری است.");
    public static Error NodeMetadataInvalid() => new("coding.node_metadata_invalid", "مشخصات توصیفی گره از نظر طول یا نویسه معتبر نیست.");
    public static Error NodeQueryInvalid() => new("coding.node_query_invalid", "فیلتر، ترتیب یا محدوده صفحه معتبر نیست.");

    public const string NodeDuplicateCodeCode = "coding.node_duplicate_code";
    public const string NodeScopeMismatchCode = "coding.node_scope_mismatch";
    public const string NodeWeightInvalidCode = "coding.node_weight_invalid";
    public const string NodeSortOrderInvalidCode = "coding.node_sort_order_invalid";
    public const string NodeClassificationInvalidCode = "coding.node_classification_invalid";
    public const string NodeHasChildrenCode = "coding.node_has_children";
    public const string TreeDepthExceededCode = "coding.tree_depth_exceeded";
    public const string TreeChildrenLimitExceededCode = "coding.tree_children_limit_exceeded";
    public const string TreeCycleDetectedCode = "coding.tree_cycle_detected";
    public const string UnauthorizedCode = "coding.unauthorized";
    public const string StoreUnavailableCode = "coding.store_unavailable";

    public static Error LevelCodeInvalid() =>
        new(LevelCodeInvalidCode, "کد سطح ساختار شکست نامعتبر است؛ فقط حروف کوچک انگلیسی، رقم و زیرخط مجاز است.");

    public static Error LevelNotFound() =>
        new(LevelNotFoundCode, "سطح ساختار شکست کار پیدا نشد.");

    public static Error LevelInactive() =>
        new(LevelInactiveCode, "سطح انتخاب‌شده غیرفعال است.");

    public static Error LevelDuplicateCode() =>
        new(LevelDuplicateCodeCode, "سطحی با این کد قبلاً ثبت شده است.");

    public static Error LevelDuplicateTitle() =>
        new(LevelDuplicateTitleCode, "سطحی با این نام قبلاً ثبت شده است.");

    public static Error LevelSystemProtected() =>
        new(LevelSystemProtectedCode, "سطح پیش‌فرض سامانه قابل حذف نیست.");

    public static Error LevelInUse() =>
        new(LevelInUseCode, "این سطح در گره‌های ساختار شکست استفاده شده و قابل حذف نیست.");

    public static Error ParentLevelInvalid() =>
        new(ParentLevelInvalidCode, "سطح انتخاب‌شده با سطح گره والد سازگار نیست.");

    public static Error NodeNotFound() =>
        new(NodeNotFoundCode, "گره ساختار شکست کار پیدا نشد.");

    public static Error ParentNodeNotFound() =>
        new(ParentNodeNotFoundCode, "گره والد در محدوده مجاز پیدا نشد.");

    public static Error NodeDuplicateCode() =>
        new(NodeDuplicateCodeCode, "گره‌ای با این کد در ساختار شکست وجود دارد.");

    public static Error NodeScopeMismatch() =>
        new(NodeScopeMismatchCode, "محدوده برنامه یا زیرپروژه گره با والد خود سازگار نیست.");

    public static Error NodeWeightInvalid() =>
        new(NodeWeightInvalidCode, "وزن گره نمی‌تواند منفی باشد.");

    public static Error NodeSortOrderInvalid() =>
        new(NodeSortOrderInvalidCode, "ترتیب نمایش گره نمی‌تواند منفی باشد.");

    public static Error NodeClassificationInvalid() =>
        new(NodeClassificationInvalidCode, "سطح طبقه‌بندی گره معتبر نیست.");

    public static Error NodeHasChildren() =>
        new(NodeHasChildrenCode, "گره دارای زیرمجموعه یا پیوند مسئولیت است و قابل حذف نیست؛ در صورت نیاز غیرفعال کنید.");

    public static Error TreeDepthExceeded(int maxDepth) =>
        new(TreeDepthExceededCode, $"عمق درخت ساختار شکست نمی‌تواند بیش از {maxDepth} سطح باشد.");

    public static Error TreeChildrenLimitExceeded(int maxChildren) =>
        new(TreeChildrenLimitExceededCode, $"تعداد فرزندان یک گره نمی‌تواند بیش از {maxChildren} مورد باشد.");

    public static Error TreeCycleDetected() =>
        new(TreeCycleDetectedCode, "ساختار والد گره دارای حلقه نامعتبر است.");

    public static Error Unauthorized() =>
        new(UnauthorizedCode, "شما مجوز انجام این عملیات را ندارید.");

    public static Error StoreUnavailable() =>
        new(StoreUnavailableCode, "دسترسی به مخزن ساختار شکست پیکربندی نشده است.");
}
