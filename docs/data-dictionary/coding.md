# فرهنگ داده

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
| `id` | uuid | شناسه داخلی |
| `is_active` | boolean | وضعیت فعال |
| `level_id` | uuid | شناسه سطح ساختار شکست |
| `parent_id` | uuid | شناسه گره والد |
| `program_id` | uuid | شناسه برنامه کلان |
| `sort_order` | integer | ترتیب نمایش |
| `subproject_id` | uuid | شناسه زیرپروژه |
| `title` | character varying(250) | عنوان گره |
| `title_normalized` | character varying(250) | عنوان نرمال‌شده گره |
| `weight` | numeric(9,4) | وزن گره |
