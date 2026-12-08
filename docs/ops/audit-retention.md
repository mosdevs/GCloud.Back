# نگهداری لاگ ممیزی (Audit retention)

- **قطعه:** P072
- **مرحله:** ۷
- **الزام:** NFR-09، SEC-04، SEC-05

Audit rows remain recoverable for at least ten years after the related project ends; an unknown project end date prevents retention expiry. The app role can insert them and cannot change or drop them. SIEM delivery is a later, separate step.

## مدت نگهداری

سوابق باید حداقل **ده سال پس از پایان پروژه مرتبط** قابل بازیابی بمانند (پرسش ۱۲، NFR-09)، نه ده سال از `occurred_at`. تا وقتی تاریخ پایان پروژه معلوم و ثبت نشده، مهلت نگهداری منقضی نمی‌شود. برای پارتیشن شامل چند پروژه، دیرترین مهلت پروژه‌های مرتبط ملاک است؛ وجود پروژه با پایان نامعلوم مانع انقضای پارتیشن است. مدل تاریخچه، پشتیبان و نسخه سرد هم همین مهلت و قابلیت بازیابی را حفظ می‌کنند. اعلام مدت قانونی کوتاه‌تر به‌تنهایی این کف را کاهش نمی‌دهد؛ کاهش فقط پس از تغییر صریح و مصوب الزام محصول مجاز است. مدت قانونی طولانی‌تر ملاک نگهداری است.

## پارتیشن

جدول `audit.events` ماهانه و به وقت UTC پارتیشن شده است (`PARTITION BY RANGE (occurred_at)`). نام فرزند `events_yYYYYmMM` است. از ۲۰۲۶-۰۱ تا ۲۰۲۸-۱۲ از قبل ساخته می‌شود. ماه‌های بعد را `audit.ensure_month_partition` در همان تراکنش درج می‌سازد.

زنجیره درهم به مرز ماه یا روز وابسته نیست (ADR 0005). اولین رکورد یک روز UTC، درهم آخرین رکورد روز پرشده قبلی را در `previous_hash` دارد.

## آرشیو سرد

فقط نقش `govcloud_migrator` (مالک جدول)، با مجوز صریح عملیات، و فقط پس از احراز پایان مهلت نگهداری همه پروژه‌های مرتبط این کار را می‌کند. این سند مجوز اجرای عملیات مخرب نیست:

1. تاریخ پایان پروژه‌ها و مهلت نگهداری را ثبت و وارسی کنید؛ اگر هر تاریخ پایان نامعلوم است یا مهلتی باقی است، پارتیشن جدا یا حذف نمی‌شود. پس از احراز همه مهلت‌ها، پارتیشن ماه را `DETACH` کنید.
2. از پارتیشن جداشده `pg_dump` بگیرید و فایل را روی ذخیره سرد بگذارید. دامپ را در مخزن کد نگذارید.
3. ردیف‌های `audit.siem_export_queue` همان بازه را، بعد از پر شدن `exported_at` یا همراه خود بایگانی، با همین نقش حذف کنید. قید خارجی به `audit.events` نیست تا `DETACH` به صف گیر نکند.
4. `DROP` پارتیشن فقط پس از آزمون بازیابی نسخه سرد و تطبیق شمار ردیف دوره، احراز مهلت همه پروژه‌ها و مجوز صریح عملیات مجاز است. جابه‌جایی ذخیره‌سازی هرگز مهلت نگهداری را کوتاه نمی‌کند؛ هر نسخه سردی که حامل سوابق مشمول نگهداری است باید تا پایان مهلت همان سوابق قابل بازیابی بماند.

`govcloud_app` حق `DROP`، `TRUNCATE`، `DELETE` و `UPDATE` روی `audit.events` و پارتیشن‌هایش را ندارد. تریگر `BEFORE UPDATE` / `BEFORE DELETE` حتی برای مالک هم یک بایت داخل ردیف را عوض نمی‌کند. آرشیو با جدا کردن پارتیشن است، نه با `UPDATE`.

## خروجی SIEM

مصرف‌کننده `SiemExportProcessor` بعد از commit درج محلی کار می‌کند.

- درج رویداد و درج `audit.siem_export_queue` در یک تراکنش است. اگر تراکنش کسب‌وکار برگردد، هر دو برمی‌گردند.
- بعد از commit، شکست SIEM رویداد را برنمی‌گرداند. صف `attempt_count` و `next_attempt_at` و `last_error` را به‌روز می‌کند (SEC-05).
- `govcloud_app` فقط روی `audit.siem_export_queue` حق `UPDATE` دارد. `DELETE` این صف و هر تغییری روی `audit.events` برای این نقش نیست.
- `Integrations:Siem=false` (پیش‌فرض): `NoOpSiemExportSink` فایلی نمی‌نویسد و به SIEM کارفرما وصل نمی‌شود. صف تخلیه می‌شود تا بی‌نهایت رشد نکند. این تکمیل مرحله ۲۶ نیست. ردیفی که در این حالت صادر شده، با روشن کردن بعدی دوباره به فایل نمی‌رود.
- `Integrations:Siem=true`: درگاه مرحله ۷ فایل NDJSON در `Integrations:SiemFile:Directory` است. نام فایل `audit-siem-yyyy-MM-dd.ndjson` است. هر خط شناسه، کنش، زمان و درهم است و خلاصه تغییر، رمز و متن سند ندارد. endpoint کارفرما مرحله ۲۶ است.

اگر فرایند بعد از نوشتن فایل و قبل از ثبت `exported_at` قطع شود، تلاش بعدی ممکن است یک خط تکراری بنویسد. درج محلی دوباره انجام نمی‌شود.

## فرمان وارسی زنجیره

پروژه `src/GovCloud.AuditChainVerify`. رشته اتصال `ConnectionStrings:Primary` از متغیر محیط یا `appsettings.json` کنار خروجی برنامه است. نقشی که `SELECT` روی `audit.events` دارد کافی است (`govcloud_app`). رمز را در فایل متعهدشده نگذارید.

بازه `--from` و `--to` روزهای UTC و شامل هر دو سر است. فرمان نوک زنجیره بلافاصله قبل از `--from` را هم می‌خواند تا پیوند بین‌روزی روز اول بازه سنجیده شود. اگر زنجیره از همان روز شروع شده باشد، اولین رکورد باید به درهم آغازین (۳۲ بایت صفر) وصل باشد.

```powershell
$env:ConnectionStrings__Primary = "<govcloud_app connection string>"
dotnet run --project src/GovCloud.AuditChainVerify -- --from 2026-11-30 --to 2026-12-02
```

| نتیجه | خروج | خروجی خطا | معنی |
| --- | --- | --- | --- |
| زنجیره سالم | ۰ | stdout برابر `OK` | بازه و پیوند به نوک قبلی درست است |
| دستکاری یک بایت داخل روز | ۲ | `audit.hash_mismatch` | محتوای رکورد با درهم ذخیره‌شده نمی‌خواند |
| گسست پیوند بین‌روزی | ۲ | `audit.chain_broken` | `previous_hash` رکورد روز بعد، درهم رکورد قبلی نیست |
| آرگومان یا خواندن زنجیره | ۱ | `audit.verify_failed` یا متن راهنما | رشته اتصال چاپ نمی‌شود |

آزمون واحد این سه نتیجه را روی زنجیره چندروزه می‌سنجد. آزمون یکپارچگی همان فرمان را روی ردیف ذخیره‌شده، از جمله بعد از تغییر یک بایت `record_hash` و بعد از عوض کردن `previous_hash` بین‌روزی، قرمز می‌کند. آن تغییر در پایگاه فقط با تعلیق تریگر برای خود آزمون انجام می‌شود؛ نقش برنامه این `UPDATE` را ندارد.

## English summary

Keep `audit.events` recoverable for at least ten years after the related project ends, in monthly UTC partitions. Unknown project completion dates prevent expiry; a shared partition follows the latest applicable project deadline. Cold archive (detach, dump, verify recovery, then drop) requires expiry of every applicable deadline and explicit operational authorization. Cold copies and backups preserve the same recovery obligation; shorter legal guidance alone does not waive NFR-09 without an explicitly approved product requirement change. The runtime role cannot drop or update event rows. `SiemExportProcessor` retries through `audit.siem_export_queue`; a SIEM failure does not roll back a committed audit insert. The stage 7 gateway is an NDJSON file when `Integrations:Siem` is true. The employer SIEM endpoint remains stage 26. The verify command exits 0 with `OK` on a healthy range, and exits 2 with `audit.hash_mismatch` or `audit.chain_broken` for an in-day one-byte change or a broken inter-day link.

## بازردیابی CV1-005 — مرجع جدید

مرجع فعال `ElzamatSanad.docx` است. ظرفیت، MFA، قفل تلاش ناموفق، حد نگهداری ده‌سال، RPO/RTO و ASVS L2 موجود تصمیم‌های امن قبلی‌اند؛ سند جدید اعداد آن‌ها را عیناً تجویز نمی‌کند. تا تصویب سیاست جایگزین کاهش نمی‌یابند. جزئیات قانونی نگهداری/آرشیو/حذف در §۸-۱۰-۶/۷ همچنان نیازمند تعیین تکلیف کارفرماست. Keycloak داخلی طبق ADR0015 مستقل از LDAP/SSO است؛ realm و DB هویت هر دو باید پشتیبان داشته باشند. تمرین dump قبلی حفظ می‌شود و اثبات PITR/RPO/RTO نیست. `Integrations:Ldap` و اتصال SIEM کارفرما و runtime جانشینی موکول‌اند؛ وجود تنظیمات یا port به معنی اتصال واقعی نیست. راه‌اندازی آزمایشی و تغییر کد مجوز deploy یا بازیابی مخرب محیط عملیاتی نیست.
