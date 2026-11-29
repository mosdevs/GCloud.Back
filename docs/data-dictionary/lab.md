# فرهنگ داده

## lab.lab_note

یادداشت آزمایشی

| ستون | نوع | توضیح |
| --- | --- | --- |
| `body` | text | متن یادداشت |
| `business_code` | text | کد معنادار کسب‌وکار |
| `created_at` | timestamp with time zone | زمان ایجاد |
| `created_by` | uuid | ایجادکننده |
| `deleted_at` | timestamp with time zone | زمان حذف منطقی |
| `deleted_by` | uuid | حذف‌کننده |
| `id` | uuid | شناسه داخلی |
| `recorded_at` | timestamp with time zone | زمان ثبت در سامانه |
| `recorded_to` | timestamp with time zone | پایان بازه ثبت |
| `supersedes_id` | uuid | شناسه ردیف جایگزین‌شده |
| `valid_from` | timestamp with time zone | آغاز اعتبار کسب‌وکار |
| `valid_to` | timestamp with time zone | پایان اعتبار کسب‌وکار |

## lab.lab_project_row

ردیف آزمایشی محدوده زیرپروژه

| ستون | نوع | توضیح |
| --- | --- | --- |
| `business_code` | text | کد معنادار کسب‌وکار |
| `classification_code` | text | طبقه‌بندی |
| `created_at` | timestamp with time zone | زمان ایجاد |
| `created_by` | uuid | ایجادکننده |
| `deleted_at` | timestamp with time zone | زمان حذف منطقی |
| `deleted_by` | uuid | حذف‌کننده |
| `id` | uuid | شناسه داخلی |
| `subproject_id` | uuid | شناسه زیرپروژه |

