# گزارش اصلاح بخش موجود تا P082 بر پایه سند جدید

وضعیت این گزارش: **در حال راستی‌آزمایی — منتظر نتیجه نهایی**. این متن پیش‌نویس تحویل است؛ هیچ نتیجهٔ آزمون در حال اجرا، اتصال double یا checkbox به‌عنوان پذیرش کامل معرفی نشده است.

## مبنا و مرز کار

مرجع فعال `ElzamatSanad.docx` و فهرست اصلاحات `ChangingV1Pieces.md` است. محدوده همان ۴۳ تکهٔ پیش‌تر انجام‌شده تا P082 است. P083 و ادامه، موتور کدینگ، جابه‌جایی/نسخه‌برداری ساختار، Workflow، Intake، اتصال‌های واقعی دریافت و ماژول‌های آینده در این نوبت اجرا نشده‌اند. سند PDF قدیمی ناموجود است؛ ارجاعات تاریخی به آن صرفاً سابقه‌اند و از آن‌ها پوشش سند جدید استنتاج نمی‌شود.

اسناد ورودی کاربر (`ChangingV1Pieces.md`، `ElzamatSanad.docx` و گزارش تطبیق قبلی) پیش از این نوبت در working tree موجود بودند؛ ایجاد آن‌ها به پیاده‌سازی این نوبت نسبت داده نمی‌شود. تغییرات قبلی کاربر حفظ شده‌اند.

## تغییرات پیاده‌شده و ردیابی

| اصلاح | نتیجهٔ موجود در سورس/سند | پذیرش نهایی |
| --- | --- | --- |
| CV1-001، CV1-002 | مرجع فعال در AGENTS/plan و اسناد مرتبط بازردیابی؛ ADRهای 0002/0003 تأیید مبدأ، پذیرش فنی و انتشار را تفکیک می‌کنند. تاریخچه و اصلاحیهٔ PublishedFact حفظ شده است. | منتظر نتیجه نهایی |
| CV1-003، CV1-005 | ADR 0015، Keycloak اختصاصی سامانه را احراز مستقل می‌داند؛ LDAP/SSO سازمانی شرط اولیه نیست. مالکیت credential، MFA، نشست و بازیابی از حساب و مجوز محلی جدا شده؛ سیاست‌های عددی قدیمی تصمیم قبلی معرفی می‌شوند. | منتظر نتیجه نهایی |
| CV1-004، CV1-010 | ADR 0013/0014: ProgramId موجود محدودهٔ کلان‌پروژه است؛ زیرپروژه شناسهٔ مستقل دارد؛ ظرف ابر دولت wildcard نیست. adapter Coding تعلق زیرپروژه را برای مدیریت و ممیزی اثبات می‌کند. | منتظر نتیجه نهایی |
| CV1-006 | realm/Compose موجود حفظ و مسیر احراز مستقل برای بازاعتبارسنجی واقعی آماده؛ ورود ماشین/انسان، JWT، MFA، lockout و حساب غیرفعال در مجموعهٔ رگرسیون قرار دارند. | آزمون‌های واقعی در حال اجرا؛ نتیجه جایگزین شود |
| CV1-007 | شرح، هدف، محدوده، نوع اعلامی و وضعیت اجرای nullable به مدل/فرمان/DTO/API گره افزوده؛ IsActive مستقل؛ validation، normalization و ممیزی تغییر برقرار است. شناسه و روابط OBS/RACI حفظ شده‌اند. | منتظر نتیجه نهایی |
| CV1-008 | عنوان نرمال‌شده میان فرزندان یک والد و ریشه‌های ظرف واحد یکتا؛ inactive عنوان را رزرو و soft-delete آزاد می‌کند. قید DB با NULLS NOT DISTINCT و migration preflight تراکنشی، تعارض را بدون rename/ادغام/حذف خودکار رد می‌کند. | آزمون Postgres و migration منتظر نتیجه نهایی |
| CV1-009 | فیلتر عنوان/کد، نوع/وضعیت، سطح/مسئول و مرتب‌سازی whitelist با شناسهٔ tie-breaker؛ offset حداکثر۱۰۰۰۰۰ و limit حداکثر۲۰۰؛ فیلتر و صفحه‌بندی در DB و با RLS. | منتظر نتیجه نهایی |
| CV1-011، CV1-012 | سیاست اجرایی identity.authorization_policy_rule جای منبع ثابت تصمیم را گرفته؛ ماتریس قدیمی فقط seed یک‌باره است. lookup هر درخواست snapshot تازه می‌سازد؛ خطای DB/سیاست فاقد grant می‌ماند. | منتظر نتیجه نهایی |
| CV1-013 | نقش سفارشی حساس به MFA وابسته؛ مرز مدیر/ممیز/ماشین و own-result حفظ؛ RACI از کد پایدار نقش استفاده می‌کند و اعطای اختیار نیست. | منتظر نتیجه نهایی |
| CV1-014، CV1-015 | API تعریف/ویرایش نقش و سیاست، تخصیص/اصلاح/لغو دائمی یا مدت‌دار؛ مدیر انسانی همان کلان‌پروژه با MFA، منع خودارتقایی، مالکیت scope، کنترل نسخه و ممیزی اتمی. | منتظر نتیجه نهایی |
| CV1-016، CV1-017 | ایجاد حساب در حالت فاقد نقش، ویرایش محدود مشخصات، Suspended/Disabled/Active؛ شکست ایجاد، حساب ناقص را دارای دسترسی نمی‌کند. تعلیق/غیرفعال‌سازی محلی پیش از retry ابطال خارجی؛ reactivation scope لغوشده را بازسازی نمی‌کند. | منتظر نتیجه نهایی |
| CV1-018 | تغییر رمز و self service در account console ارائه‌دهنده؛ بازیابی مدیریتی استاندارد با lifespan محدود و rate limit، بدون credential store موازی و API عمومی افشاکنندهٔ وجود حساب. | **تکمیل واقعی recovery/SMTP و مرورگر باید آزموده شود؛ HTTP202 به‌تنهایی پذیرش نیست** |
| CV1-019 | مشاهدهٔ حداقل فرادادهٔ نشست با handle هش‌شدهٔ مالک‌محور؛ ابطال منفرد در صف durable، پاسخ202 pending، worker دارای lease/retry و ممیزی پایان کار؛ session خام در DTO نیست. | آزمون outage/restart و اثر بر درخواست بعد منتظر نتیجه نهایی |
| CV1-020 | دعوت رسمی، MFA، scope و مصرف تکرارپذیر ContractEnded حفظ؛ مرجعیت دادهٔ بیرونی اختیار ثبت/تأیید اضافی پیمانکار ایجاد نمی‌کند. | منتظر نتیجه نهایی |
| CV1-021 | LOGOUT/LOGOUT_ERROR در pull/inbox/checkpoint فعلی؛ موفقیت خروج صریح از expiry/revoke تفکیک و زمان رخداد مبدأ از زمان دریافت جداست؛ deduplication/rollback باقی است. | منتظر نتیجه نهایی |
| CV1-022 | خواندن محدود Audit با actor/action/time و scope صریح، projection حداقل داده و cursor پایدار؛ رویداد سراسری نیازمند capability محافظت‌شدهٔ پیش‌فرض false است. | منتظر نتیجه نهایی |
| CV1-023 | CSV با مجوز Export مستقل، predicate مشترک، سقف۵۰۰۰، ضدفرمول و لغو؛ آماده‌سازی/شکست ثبت می‌شود و خطای ممیزی مانع فایل است. این رخداد ادعای تحویل شبکه نمی‌کند. | منتظر نتیجه نهایی |
| CV1-024 | اسناد، فرهنگ داده، OpenAPI و پیش‌نویس جایگزینی pieces آماده؛ بازبینی مستقل کد/امنیت انجام و ایرادهای شناسایی‌شده اصلاح شده‌اند. | **هنوز قابل بستن نیست؛ جمع‌بندی فرمان‌ها و رگرسیون منتظر نتیجه نهایی است** |

## فایل‌ها

چهار ADR جدید 0013 تا0016 تصمیم‌های لازم را پیش از تغییرات مربوط ثبت می‌کنند. تغییرات کد در Host و سه ماژول موجود Identity، Coding و Audit قرار دارند؛ بسته یا ماژول محصول تازه‌ای برای قابلیت آینده اضافه نشده است. migrationها صریح‌اند و snapshotهای EF/فرهنگ داده به‌روز می‌شوند. فهرست دقیق snapshot فایل‌ها در انتهای گزارش آمده و پس از ویرایش نهایی `pieces.md` باید بازتولید شود.

فایل حذف‌شده: در snapshot فعلی **هیچ**. عملیات commit، push، merge، deploy، reset و مهاجرت روی محیط عملیاتی انجام نشده است.

## فرمان‌ها و نتیجهٔ واقعی

SDK نصب‌شدهٔ محلی 10.0.404 در feature band مجاز global.json است؛ Docker CLI به engine Linux از مسیر SSH موجود وصل می‌شود. Testcontainers .NET به‌صورت خودکار context SSH را مصرف نکرد و در اجرای محلی پیش از بدنهٔ آزمون روی npipe شکست خورد. برای آزمون واقعی، اجرای موقت در container رسمی SDK با دسترسی موجود Docker و API proxy فقط روی loopback آماده شده است؛ پورت سرویس آزمایشی عمومی نمی‌شود. نتیجهٔ اجرای نهایی و پاک‌سازی ابزار/کانتینر موقت باید اینجا ثبت شود. این فعالیت ابزار آزمون است و استقرار محصول نیست.

| فرمان/مجموعه | نتیجهٔ واقعاً مشاهده‌شده تا تدوین draft | نتیجهٔ نهایی |
| --- | --- | --- |
| `dotnet restore GovCloud.slnx --locked-mode` | exit0 طبق اجرای این نوبت | منتظر نتیجه نهایی/ثبت log |
| `dotnet build GovCloud.slnx --no-restore -warnaserror` | build نهایی پس از آخرین اصلاح binding در حال اجرا | منتظر نتیجه نهایی |
| Architecture unit | ۲۳ موفق | منتظر تطبیق با source نهایی |
| Audit unit | ۵۰ موفق | منتظر تطبیق با source نهایی |
| Coding unit | ۶۱ موفق؛ شامل۱۱ مورد metadata/query جدید | منتظر تطبیق با source نهایی |
| Identity unit | ۲۴۸ موفق | منتظر تطبیق با source نهایی |
| SharedKernel unit | ۱۳۶ موفق | منتظر تطبیق با source نهایی |
| Host بدون سرویس زنده | ۱۰۰ موفق، یک شکست؛ شکست binding includeInactive اجباری شناسایی و root آن را nullable/default false اصلاح کرده است | **اجرای مجدد لازم؛ موفق اعلام نشود** |
| Host با Keycloak واقعی | منتظر اجرای runner Linux | منتظر نتیجه نهایی |
| Persistence با Postgres واقعی | اجرای Windows پیش از test body به‌علت npipe شکست؛ تست‌های جدید هنوز پذیرفته نیستند | منتظر نتیجه runner Linux |
| `dotnet format GovCloud.slnx --verify-no-changes` | منتظر اجرای نهایی پس از تمام اصلاحات | منتظر نتیجه نهایی |
| اسکن آسیب‌پذیری مطابق CI | منتظر ثبت فرمان و نتیجهٔ واقعی | منتظر نتیجه نهایی |
| `git diff --check` و بازبینی diff نهایی | بازبینی انجام شده؛ تغییرات پایانی نیازمند check نهایی هستند | منتظر نتیجه نهایی |

شمارش واحدهای مشاهده‌شده ۵۱۸ آزمون موفق است؛ این عدد جایگزین پذیرش Host/Persistence واقعی و اجرای مجدد روی source نهایی نیست. جمع نهایی باید پس از پایان آزمون‌ها جایگزین شود.

## شواهد رفتاری قابل ردیابی

| Requirement | Evidence |
| --- | --- |
| normalization و مستقل‌بودن وضعیت اجرای Coding | `Metadata_normalizes_source_labels_and_preserves_independent_activity_status` |
| legacy null، مرز طول و رد تغییر اتمی نامعتبر | `Legacy_metadata_is_nullable_and_whitespace_is_not_a_status`، `Exact_metadata_limits_are_accepted_and_invalid_update_is_atomic` |
| ورودی کنترل‌دار و query نامعتبر | `Metadata_control_characters_are_rejected`، `Query_rejects_invalid_bounds_and_unlisted_sort`، `Query_accepts_exact_bounds_and_rejects_invalid_filter_ids_or_controls` |
| قرارداد HTTP Coding | `Node_api_roundtrips_metadata_and_rejects_invalid_query_or_metadata` — اجرای مجدد پس از اصلاح binding لازم است |
| قید همزمان، عنوان والد متفاوت، غیرفعال/حذف و ویرایش متعارض | `Sibling_title_constraint_normalizes_create_update_and_concurrent_requests` — منتظر Postgres واقعی |
| فیلتر ترکیبی/مرتب‌سازی/صفحه و scope در DB | `Combined_filters_sort_page_and_scope_are_applied_in_postgres` — منتظر Postgres واقعی |
| تعلق زیرپروژه و عدم عبور کلان‌پروژه | `Coding_scope_ownership_matches_macroproject_and_rejects_other_or_unknown_scopes` — منتظر Postgres واقعی |
| migration دادهٔ موجود و refusal امن تکرار | `Existing_database_migration_preserves_ids_and_refuses_duplicates_without_partial_changes` — منتظر Postgres واقعی |
| metadata/پیوند مسئول و ممیزی DB | `Metadata_roundtrip_filters_and_audit_preserve_existing_links` — منتظر Postgres واقعی |
| جدایی View/Export و cursor ممیزی | `Read_enforces_scope_view_only_export_and_stable_next_page` |
| منع خروجی هنگام شکست ممیزی | `Export_requires_grant_records_preparation_and_fails_closed_when_audit_fails` |
| خطای query و شکست واقعی آماده‌سازی | `Unauthenticated_and_invalid_time_are_rejected_and_unknown_failure_is_not_exported` |
| ضدفرمول، حدحجم و لغو CSV | `Csv_neutralizes_formula_cells_and_escapes_quotes`، `Csv_supports_empty_result_and_observes_cancellation` |
| مدیریت policy/lifecycle و ابطال durable | مجموعه‌های `ManagedPolicyTests`، `ManagedPolicyPersistenceTests`، `IdentityAccountLifecycleTests`، `IdentityAccountLifecyclePersistenceTests`، `SingleSessionRevocationPersistenceTests`؛ نام تست و نتایج نهایی از گزارش runner باید افزوده شود |

## امنیت و بازبینی

- JWT فقط اثبات هویت است؛ نقش و سیاست از DB محلی می‌آیند. نبود سیاست، outage، scope خالی و حساب غیرفعال اختیار ایجاد نمی‌کنند.
- مجوز اداره، خودارتقایی، واگذاری بیش از سقف، مرز نقش‌های ویژه و MFA در Application/Policy محدود شده‌اند؛ caller-supplied ProgramId به‌تنهایی scope معتبر نیست.
- RLS و transaction-local settings حفظ؛ adapter scope فقط پس از اثبات اختیار caller به کلان‌پروژه استفاده می‌شود. SQL ممیزی پارامتری و runtime بدون UPDATE/DELETE رویداد است.
- credential/token/session خام در پاسخ‌های مدیریتی نیست. recovery بر ارائه‌دهنده متکی است؛ DTO نشست handle هش‌شده دارد و pending به‌عنوان logout موفق جعل نمی‌شود.
- تغییر داده/مجوز و ممیزی اتمی؛ صف ابطال خارجی safe local state را در outage بازنمی‌گرداند. migration تکرار عنوان بدون تصمیم انسانی، داده را اصلاح نمی‌کند.
- خروجی ممیزی حداقل فراداده، بدون summary/IP/hash/token، دارای no-store و سقف حجم است؛ confidential مجوز مستقل و ممیزی مشاهده می‌خواهد.
- بازبینی مستقل، دسترسی سراسری ناشی از مدیریت یک کلان‌پروژه، ممیزی اشتباه ردیف lookahead و نادیده‌گرفتن limit نامعتبر export را شناسایی کرد؛ اصلاح capability محافظت‌شده، بررسی خود page و validation خروجی به سورس/آزمون افزوده شده و نتیجهٔ نهایی آن‌ها هنوز باید ثبت شود.
- هیچ ادعای گواهی ASVS، نفوذسنجی، پذیرش تولید یا تمرین نهایی RPO/RTO مطرح نیست.

## محدودیت‌ها و بخش‌های راستی‌آزمایی‌نشده

1. تا پایان آزمون‌های واقعی و build/format/اسکن، کار **در حال راستی‌آزمایی** است و CV1-024 کامل نیست. هر معیار اجرا‌نشده باید باز بماند.
2. پایان واقعی recovery، تحویل SMTP، token منقضی/مصرف‌شده و رفتار مرورگر account console نیازمند شاهد زنده‌اند؛ HTTP202 و test double جانشین آن نیستند. idle expiry و session admission نیز به نتایج live وابسته‌اند.
3. نوع و وضعیت اجرای پروژه برچسب اعلامی bounded هستند؛ سند vocabulary مصوب enum نداده است. مسیر Intake/منبع/lineage آینده ساخته نشده و این فیلدها اختیار ویرایش اطلاعات تأییدشدهٔ مبدأ را جعل نمی‌کنند.
4. LDAP واقعی، SIEM کارفرما، producer Contracts و اجرای جانشینی وابسته به Workflow همان port/قابلیت موکول قبلی‌اند. برنامهٔ عمومی تنظیمات، Reporting/PDF، موتور کدینگ P083، move و snapshot اجرا نشده‌اند.
5. backup قبلی و کف نگهداری امن حفظ شده؛ از اسناد یا تمرین dump قبلی، پذیرش نهایی PITR، ظرفیت، بار/فشار و RPO/RTO نتیجه گرفته نمی‌شود.
6. اگر مخزن ممیزی از دسترس خارج باشد، ثبت رخداد شکست آماده‌سازی تضمین‌شدنی نیست؛ مسیر تحویل فایل در این حالت بسته است. رخداد prepared فقط آماده‌شدن فایل را اثبات می‌کند.
7. Graphify MCP، recall/remember و CLI در این نشست در دسترس نبودند. بررسی ساختار/اثر تغییر با سورس واقعی، جست‌وجوی محدود و آزمون انجام شد؛ نتیجه Graphify ساخته یا ادعا نشده است. برخی نام‌های legacy AGENTS مانند csharp-coding-standards، efcore-patterns، slopwatch و crap-analysis در فهرست نصب‌شده موجود نبودند؛ اسکیل ساختگی اجرا نشده است. اسکیل‌های واقعی dotnet، ASP.NET Core، EF Core، xUnit و code-testing و راهنمای .NET آزمون استفاده شده‌اند. کیفیت با analyzer/build/review موجود بررسی می‌شود و نتیجهٔ check اجرا‌نشده پنهان نمی‌شود.
8. ابزار background tunnel محلی توسط بررسی خودکار اجرا رد شد؛ مسیر جایگزین بدون تونل، runner موقت Linux با loopback Docker API انتخاب شد. هیچ درخواست تأیید تکراری برای کار مجاز داده نشده است؛ نتیجه و پاک‌سازی runner باید پیش از گزارش نهایی ثبت شود.

## snapshot فهرست فایل‌های این نوبت

این فهرست از وضعیت واقعی working tree هنگام تدوین draft تولید شده است. سه ورودی untracked اولیهٔ کاربر حذف شده‌اند؛ فایل همین گزارش و ویرایش نهایی pieces باید به snapshot نهایی افزوده شوند.

### فایل‌های ایجادشده

- `docs/adr/0013-cv1-coding-metadata.md`
- `docs/adr/0014-cv1-managed-policy.md`
- `docs/adr/0015-cv1-independent-identity.md`
- `docs/adr/0016-cv1-audit-read-export.md`
- `docs/data-dictionary/identity-policy.md`
- `src/GovCloud.Host/Composition/AuditEndpoints.cs`
- `src/GovCloud.Host/Composition/IdentityAccountEndpoints.cs`
- `src/GovCloud.Host/Composition/IdentityPolicyEndpoints.cs`
- `src/modules/Audit/GovCloud.Modules.Audit.Application/AuditLogRules.cs`
- `src/modules/Audit/GovCloud.Modules.Audit.Application/IAuditLogReader.cs`
- `src/modules/Audit/GovCloud.Modules.Audit.Application/UnconfiguredAuditLogReader.cs`
- `src/modules/Audit/GovCloud.Modules.Audit.Contracts/AuditLogQuery.cs`
- `src/modules/Audit/GovCloud.Modules.Audit.Infrastructure/Persistence/NpgsqlAuditLogReader.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Application/WbsNodeQuery.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/Persistence/CodingScopeOwnershipQuery.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/Persistence/Migrations/20261207100000_AddNodeMetadataAndTitleUniqueness.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/Persistence/UnconfiguredScopeOwnershipQuery.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Application/AccountLifecycle/IdentityAccountLifecycle.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Application/AccountLifecycle/IdentityAccountService.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Application/Authorization/IIdentityPolicyService.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Application/Authorization/IdentityAdministration.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Application/Authorization/PolicyDelegation.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Contracts/AuthorizationPolicyGrant.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Contracts/IIdentityScopeOwnershipQuery.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Contracts/IdentityPolicyManagement.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Contracts/ManagedAccountView.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Domain/AuthorizationPolicyRule.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Keycloak/KeycloakAccountLifecycle.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/EfIdentityAccountStore.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/EfIdentityPolicyService.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/IdentityPolicySeeder.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/Migrations/20261207172615_ManagedAuthorizationPolicy.Designer.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/Migrations/20261207172615_ManagedAuthorizationPolicy.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/Migrations/20261207173223_AssignmentPolicyVersion.Designer.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/Migrations/20261207173223_AssignmentPolicyVersion.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/Migrations/20261207180000_ProtectedGlobalAuditCapability.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/Migrations/20261207190000_SingleSessionRevocation.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/NpgsqlSingleSessionRevocation.cs`
- `tests/integration/GovCloud.Host.IntegrationTests/AuditEndpointsTests.cs`
- `tests/integration/GovCloud.Host.IntegrationTests/Authentication/SessionAdmissionTests.cs`
- `tests/integration/GovCloud.Host.IntegrationTests/IdentityPolicyEndpointsTests.cs`
- `tests/integration/GovCloud.Persistence.IntegrationTests/AuditLogReaderTests.cs`
- `tests/integration/GovCloud.Persistence.IntegrationTests/CodingRevisionPersistenceTests.cs`
- `tests/integration/GovCloud.Persistence.IntegrationTests/IdentityAccountLifecyclePersistenceTests.cs`
- `tests/integration/GovCloud.Persistence.IntegrationTests/ManagedPolicyPersistenceTests.cs`
- `tests/integration/GovCloud.Persistence.IntegrationTests/SingleSessionRevocationPersistenceTests.cs`
- `tests/unit/GovCloud.Modules.Audit.Tests/AuditLogRulesTests.cs`
- `tests/unit/GovCloud.Modules.Coding.Tests/WbsMetadataTests.cs`
- `tests/unit/GovCloud.Modules.Identity.Tests/IdentityAccountLifecycleTests.cs`
- `tests/unit/GovCloud.Modules.Identity.Tests/KeycloakAccountLifecycleHttpTests.cs`
- `tests/unit/GovCloud.Modules.Identity.Tests/ManagedPolicyTests.cs`

### فایل‌های اصلاح‌شده

- `AGENTS.md`
- `deploy/compose/keycloak/README.md`
- `docs/adr/0002-bpmn-sidecar.md`
- `docs/adr/0003-bitemporal-published-facts.md`
- `docs/configuration-flags.md`
- `docs/data-dictionary/coding.md`
- `docs/open-questions.md`
- `docs/ops/audit-retention.md`
- `docs/ops/backup.md`
- `plan.md`
- `src/GovCloud.Host/Composition/CodingEndpoints.cs`
- `src/GovCloud.Host/Composition/LocalAccountJwtBearerEvents.cs`
- `src/GovCloud.Host/Program.cs`
- `src/modules/Audit/GovCloud.Modules.Audit.Contracts/AuditActions.cs`
- `src/modules/Audit/GovCloud.Modules.Audit.Infrastructure/AuditServiceCollectionExtensions.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Application/CodingCommands.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Application/CodingMappers.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Application/ICodingStore.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Application/IWbsNodeService.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Application/UnconfiguredCodingStore.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Application/WbsNodeService.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Contracts/WbsNodeView.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Domain/CodingErrors.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Domain/WbsNode.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/CodingServiceCollectionExtensions.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/Persistence/CodingDbContext.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/Persistence/EfCodingStore.cs`
- `src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/Persistence/Migrations/CodingDbContextModelSnapshot.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Application/Authorization/AuthorizationDecisionService.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Application/Authorization/AuthorizationGrant.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Application/Authorization/AuthorizationMatrix.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Application/Authorization/AuthorizationRlsScopes.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Application/UserAccountMapper.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Contracts/AuthenticatedAccount.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Contracts/AuthorizationSubject.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Contracts/RoleAssignmentView.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Domain/AccountStatus.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Domain/PermissionCatalog.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Domain/RoleAssignment.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Domain/RoleDefinition.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Domain/UserAccount.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/IdentityServiceCollectionExtensions.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Keycloak/IdentitySecurityWorker.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Keycloak/KeycloakAdminSecurityEventSource.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Keycloak/KeycloakSessionRevokeException.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/EfUserAccountDeactivationStore.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/IdentityDbContext.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/IdentityModuleMigrations.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/LocalAccountBySubjectQuery.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/Migrations/IdentityDbContextModelSnapshot.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/NpgsqlKeycloakSecurityEventInbox.cs`
- `src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/RaciRoleCatalog.cs`
- `tests/integration/GovCloud.Host.IntegrationTests/Authentication/FakeLocalAccountBySubjectQuery.cs`
- `tests/integration/GovCloud.Host.IntegrationTests/Authentication/KeycloakSecurityLiveTests.cs`
- `tests/integration/GovCloud.Host.IntegrationTests/CodingEndpointsTests.cs`
- `tests/integration/GovCloud.Persistence.IntegrationTests/CodingPersistenceTests.cs`
- `tests/integration/GovCloud.Persistence.IntegrationTests/ExtraAccessPersistenceTests.cs`
- `tests/integration/GovCloud.Persistence.IntegrationTests/IdentitySecurityRecoveryPersistenceTests.cs`
- `tests/integration/GovCloud.Persistence.IntegrationTests/ObsPersistenceTests.cs`
- `tests/integration/GovCloud.Persistence.IntegrationTests/RaciPersistenceTests.cs`
- `tests/unit/GovCloud.Modules.Coding.Tests/RaciServiceTests.cs`
- `tests/unit/GovCloud.Modules.Coding.Tests/WbsServiceTests.cs`
- `tests/unit/GovCloud.Modules.Identity.Tests/AuthorizationDecisionTests.cs`
- `tests/unit/GovCloud.Modules.Identity.Tests/AuthorizationRlsScopesTests.cs`
- `tests/unit/GovCloud.Modules.Identity.Tests/ClassificationAccessTests.cs`
- `tests/unit/GovCloud.Modules.Identity.Tests/ConfidentialViewAccessTests.cs`
- `tests/unit/GovCloud.Modules.Identity.Tests/KeycloakSecurityEventTests.cs`

### فایل‌های حذف‌شده

هیچ.

## اقدام نهایی پیش از تحویل

ثبت نتایج نهایی و محدودیت‌های باقی‌مانده، اعمال شرح جایگزین فقط تا P082 در pieces.md، حفظ بخش P083 به بعد، تعیین دقیق checkboxهای قابل‌پذیرش و بازخوانی diff نهایی: **منتظر نتیجه نهایی**.
