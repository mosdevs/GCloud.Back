# فرهنگ داده

## coding.obs_unit

واحد ساختار شکست سازمانی

| ستون | نوع | توضیح |
| --- | --- | --- |
| `business_code` | character varying(100) | کد معنادار کسب‌وکار |
| `created_at` | timestamp with time zone | زمان ایجاد |
| `created_by` | uuid | ایجادکننده |
| `deleted_at` | timestamp with time zone | زمان حذف منطقی |
| `deleted_by` | uuid | حذف‌کننده |
| `id` | uuid | شناسه داخلی |
| `is_active` | boolean | وضعیت فعال |
| `parent_id` | uuid | شناسه واحد والد |
| `title` | character varying(250) | عنوان واحد |
| `title_normalized` | character varying(250) | عنوان نرمال‌شده واحد |

## coding.raci_matrix

ماتریس مسئولیت فعالیت و نوع تصمیم

| ستون | نوع | توضیح |
| --- | --- | --- |
| `accountable_role_codes` | text[] | کد نقش پاسخگو |
| `business_code` | text | کد معنادار کسب‌وکار |
| `consulted_role_codes` | text[] | کد نقش‌های مشورت‌شونده |
| `created_at` | timestamp with time zone | زمان ایجاد |
| `created_by` | uuid | ایجادکننده |
| `decision_type` | character varying(64) | کد نوع تصمیم؛ خالی برای خود فعالیت |
| `deleted_at` | timestamp with time zone | زمان حذف منطقی |
| `deleted_by` | uuid | حذف‌کننده |
| `id` | uuid | شناسه داخلی |
| `informed_role_codes` | text[] | کد نقش‌های مطلع |
| `responsible_role_codes` | text[] | کد نقش‌های مسئول اجرا |
| `wbs_node_id` | uuid | شناسه گره ساختار شکست کار |

## coding.wbs_level_definition

تعریف سطح ساختار شکست کار

| ستون | نوع | توضیح |
| --- | --- | --- |
| `accepts_activities` | boolean | پذیرش فعالیت |
| `allowed_parent_level_ids` | uuid[] | شناسه‌های سطوح والد مجاز |
| `business_code` | character varying(64) | کد معنادار کسب‌وکار |
| `created_at` | timestamp with time zone | زمان ایجاد |
| `created_by` | uuid | ایجادکننده |
| `deleted_at` | timestamp with time zone | زمان حذف منطقی |
| `deleted_by` | uuid | حذف‌کننده |
| `id` | uuid | شناسه داخلی |
| `is_active` | boolean | فعال بودن سطح |
| `is_system_default` | boolean | سطح پیش‌فرض سامانه |
| `title` | character varying(150) | نام سطح |
| `title_normalized` | character varying(150) | نام نرمال‌شده سطح |

## coding.wbs_node

گره ساختار شکست کار

| ستون | نوع | توضیح |
| --- | --- | --- |
| `business_code` | character varying(100) | کد معنادار کسب‌وکار |
| `classification_code` | character varying(32) | سطح طبقه‌بندی |
| `created_at` | timestamp with time zone | زمان ایجاد |
| `created_by` | uuid | ایجادکننده |
| `deleted_at` | timestamp with time zone | زمان حذف منطقی |
| `deleted_by` | uuid | حذف‌کننده |
| `description` | character varying(4000) | شرح جزء |
| `execution_status` | character varying(100) | وضعیت اجرای اعلامی |
| `id` | uuid | شناسه داخلی |
| `is_active` | boolean | وضعیت فعال |
| `level_id` | uuid | شناسه سطح ساختار شکست |
| `objective` | character varying(4000) | هدف جزء |
| `parent_id` | uuid | شناسه گره والد |
| `program_id` | uuid | شناسه برنامه کلان |
| `project_type` | character varying(100) | نوع اعلامی پروژه یا جزء |
| `responsible_unit_id` | uuid | شناسه واحد مسئول سازمانی |
| `scope_description` | character varying(4000) | محدوده جزء |
| `sort_order` | integer | ترتیب نمایش |
| `subproject_id` | uuid | شناسه زیرپروژه |
| `title` | character varying(250) | عنوان گره |
| `title_normalized` | character varying(250) | عنوان نرمال‌شده گره |
| `weight` | numeric(9,4) | وزن گره |

