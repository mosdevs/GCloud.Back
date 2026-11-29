# فرهنگ داده

## audit.events

رویداد ممیزی افزودنی

| ستون | نوع | توضیح |
| --- | --- | --- |
| `action` | text | کنش |
| `active_role` | text | نقش فعال |
| `actor_id` | uuid | فاعل |
| `chain_sequence` | bigint | ترتیب زنجیره درهم |
| `change_summary` | jsonb | خلاصه تغییر |
| `classification_code` | text | سطح طبقه‌بندی |
| `client_ip` | text | نشانی IP |
| `entity_id` | uuid | شناسه موجودیت |
| `entity_type` | text | نوع موجودیت |
| `id` | uuid | شناسه رویداد |
| `occurred_at` | timestamp with time zone | زمان رویداد |
| `previous_hash` | bytea | درهم رکورد قبلی |
| `record_hash` | bytea | درهم این رکورد |
| `subproject_id` | uuid | زیرپروژه |
| `trace_id` | text | شناسه ردیابی |

