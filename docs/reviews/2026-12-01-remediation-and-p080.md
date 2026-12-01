# گزارش اصلاح یافته‌ها و آماده‌سازی ادامه از P081

تاریخ: ۲۰۲۶-۱۲-۰۱ — مخزن: `G:\GTest\GCloud.Back`

## دامنه و وضعیت

این گزارش ادامه گزارش مستقل `2026-12-01-independent-verification.md` است. آن گزارش سابقه نتیجه اولیه را حفظ می‌کند؛ نتیجه اصلاح و آزمون مجدد در این فایل ثبت می‌شود. کار بر working tree موجود، شامل پیاده‌سازی ثبت‌نشده P080، انجام شده است. تغییرات قبلی کاربر حفظ شده‌اند. کاربر اکنون ثبت checkpoint با commit و push را صریحاً مجاز کرده است. این گزارش به‌خودی‌خود ادعای موفقیت عملیات Git ندارد؛ شناسه commit و نتیجه واقعی push در پاسخ نهایی اجرای checkpoint ثبت می‌شود. مجوز تازه شامل استقرار یا عملیات مخرب نیست.

وضعیت checkpoint: **PARTIALLY COMPLETE**. اصلاحات منبع و مستندات در working tree آماده ثبت‌اند، ولی تأیید کامل و آمادگی قطعی شروع P081 اعلام نمی‌شود. اجرای زنده Keycloak روی HTTPS، آزمون teardown میزبان پس از اصلاح مالکیت logger، هنوز باید نتیجه قطعی بگیرند؛ build و آزمون‌های Identity checkpoint اکنون موفق‌اند و نتیجه format نهایی جدا ثبت می‌شود. ثبت checkpoint به معنای عبور از این دروازه‌ها نیست.

## تغییرات و ارتباط با یافته‌ها

| یافته | اصلاح | الزام/محدوده |
| --- | --- | --- |
| F01 | حذف MassTransit 9 و استفاده از RabbitMQ.Client موجود؛ publisher confirm، mandatory routing، پیام پایدار، manual ack پس از موفقیت و dead-letter پیام نامعتبر | NFR-07، مرحله ۳؛ ADR 0008 |
| F02 | کنترل MFA برای همه نقش‌های مؤثر خارجی/تأییدکننده در مرز API؛ فقط شواهد امضاشده `pwd` و `otp` معتبرند؛ role/attribute/ACR به‌تنهایی کافی نیست | MFA، مراحل ۵–۶؛ ADR 0006 |
| F03 | اجرای Migrator با `dotnet` و DLL متناسب با configuration و framework تست؛ حذف وابستگی به مسیر Windows/Debug/exe؛ خواندن موازی خروجی و timeout فرایند فرزند | قابلیت حمل CI و مرحله ۲ |
| F04 | اجرای formatter مخزن، حفظ قرارداد CRLF برای C# در attributes و کنترل مجدد بدون تغییر | کنترل کیفیت P015 |
| F05 | AsOf فقط فیلتر حذف منطقی را به‌صورت انتخابی کنار می‌گذارد و تاریخ حذف را نسبت به زمان گزارش بررسی می‌کند؛ فیلترهای مجوز حفظ می‌شوند | داده منتشرشده و گزارش تاریخی؛ ADR 0007 |
| F06 | concurrency token روی RecordedTo و unique index برای جانشین منتشرشده؛ رقابت دو اصلاحیه فقط یک برنده دارد | صحت تاریخچه و یکپارچگی داده؛ ADR 0007 |
| F07 | حذف revoker موفقِ بی‌اثر؛ صف پایدار هم‌تراکنش با غیرفعال‌سازی محلی، lease و تلاش مجدد؛ خطای remote نتیجه pending صریح دارد | USR-03 و مراحل ۵–۷؛ ADR 0006 |
| F08 | خواندن احرازشده رویدادهای واقعی Keycloak در سمت سرور، pagination محدود، checkpoint، inbox یکتا، ثبت اتمیک ممیزی و حذف جزئیات حساس | ورود ناموفق/قفل حساب و P071؛ ADR 0006 |
| F09 | ترکیب grant موقت معتبر و مأموریت جاری ممیز در lookup واقعی هر درخواست؛ انقضا در تصمیم بعدی اعمال می‌شود | P063، ACC-01/02 |
| F10 | نگهداری ممیزی حداقل ده سال پس از پایان پروژه؛ پایان نامشخص یعنی ادامه نگهداری؛ پارتیشن مشترک تابع دیرترین موعد است | ماندگاری ممیزی |
| F11 | وابستگی انتشار نسخه ۱ از قابلیت‌های نسخه ۲/۳ جدا و وابستگی مشروط نسخه‌ها تصریح شد | ترتیب plan و pieces |
| F12 | آسیب‌پذیری high/critical باید رفع شود یا پذیرش ریسک مکتوب صریح انسان داشته باشد؛ plan به‌تنهایی مجوز نیست | SEC-07، دروازه انتشار |
| F13 | گواهی امنیتی پیش از بهره‌برداری الزام صریح و تعیین‌نشدن مرجع، مانع بهره‌برداری ثبت شد | الزامات بهره‌برداری؛ نه مانع توسعه P081 |
| R01 | ممیزی فقط تراکنش ReadCommitted را می‌پذیرد و سطح نامناسب را پیش از دسترسی به اتصال رد می‌کند | جلوگیری از انشعاب زنجیره ممیزی؛ ADR 0007 |

### اصلاحات تکمیلی آشکارشده در آزمون و بازبینی

- محاسبه روز کاری با تاریخ مدنی شمسی انجام می‌شود؛ افزودن ۲۴ ساعت UTC در پایان DST تاریخی ایران می‌توانست دوباره همان روز مدنی را بسازد.
- تنظیم `govcloud.allowed_programs` مستقل از زیرپروژه اضافه شد. فقط محدوده معتبر سمت سرور آن را پر می‌کند؛ سیاست طبقه‌بندی همچنان restrictive است. شناسه قرارداد به‌جای زیرپروژه استفاده نمی‌شود. مجوز تازه‌ای به ماتریس نقش‌ها اضافه نشده است.
- حذف سطح WBS دارای گره پنهان‌شده توسط RLS در پایگاه رد می‌شود. قفل سطح، درج همزمان گره/ارجاع والد را با حذف منطقی هماهنگ می‌کند؛ نوشتن با snapshot isolation رد می‌شود. تابع محدود SECURITY DEFINER، search_path ثابت و بدون خروجی داده است. ADR 0009 جزئیات را ثبت می‌کند.
- seed پنج سطح WBS والد-اول و اتمیک است. خطای ارجاع پایگاه به خطای دامنه نگاشت می‌شود.
- تست دسترسی موقت به‌جای فرض خالی بودن جدول مشترک، نبود/وجود رکورد متعلق به سناریوی خودش را بررسی می‌کند؛ داده تست‌های دیگر پاک یا نادیده گرفته نشده است.
- SDK در global.json تثبیت شده و lockfileهای NuGet در CI با `--locked-mode` مصرف می‌شوند.
- مالکیت logger در کارخانه‌های تست اصلاح شده تا dispose میزبان فرزند، logger مشترک میزبان دیگر را از بین نبرد؛ رفع منبع اعمال شده ولی اجرای مجدد teardown پس از این اصلاح هنوز تأیید نشده است.
- fixture زنده Keycloak از HTTPS و گواهی کوتاه‌عمر اختصاصی با تطبیق hash گواهی استفاده می‌کند؛ HTTP غیرفعال است و اعتبارسنجی TLS تولیدی سست نشده است. نتیجه اجرای زنده این fixture هنوز معلق است.
- تعریف هشت client scope در realm واردشونده کامل شده و scope/audience حساب ادمین از مخاطب `govcloud-api` جدا شده است؛ این اصلاح پیکربندی ادعای موفقیت ورود/مدیریت زنده Keycloak نیست.

## محدوده P080 و نقطه ادامه

P080 شامل چهار لایه Coding، مدل سطح و گره WBS، پنج سطح پیش‌فرض، سطح سفارشی داده‌محور، CRUD پایه، اعتبارسنجی عمق/تعداد فرزند، دسترسی محدوده‌ای، طبقه‌بندی، ممیزی اتمیک، migration و فرهنگ داده است. پذیرش اصلی با درج سطح سفارشی در PostgreSQL واقعی و استفاده از آن برای گره بدون تغییر اسمبلی آزموده می‌شود.

OBS و واحد مسئول موضوع **P081** است. RACI، موتور صدور کد، جابه‌جایی/سابقه کد و نسخه ساختار در تکه‌های بعدی می‌مانند. مرحله ۸ کامل اعلام نمی‌شود. طبق قاعده pieces تیک انجام پس از پوش و احراز معیار پذیرش است. مجوز commit/push checkpoint صادر شده، اما وضعیت P080 و آمادگی قطعی P081 تا ثبت شواهد آزمون نهایی جدا از موفقیت Git باقی می‌ماند؛ این گزارش تیک تازه‌ای ثبت نمی‌کند.

## آزمون و کنترل کیفیت

شواهد اجرایی در `artifacts/remediation/` و اجرای اولیه مقایسه‌ای در `artifacts/independent-audit/` نگهداری می‌شوند. این مسیرها artifact محلی و خارج از Git هستند.

- بازیابی اولیه و بازسازی lockfileها: موفق.
- `dotnet list GovCloud.slnx package --vulnerable --include-transitive --format json --no-restore`: موفق؛ ۲۴ پروژه، صفر آسیب‌پذیری گزارش‌شده در بسته‌های مستقیم و انتقالی در زمان اجرا. این نتیجه تضمین کشف همه آسیب‌پذیری‌های ممکن نیست.
- ساخت میانی `dotnet build GovCloud.slnx --no-restore -warnaserror`: موفق، صفر هشدار و خطا.
- اجرای مقایسه‌ای اول: سه شکست آشکار شد؛ دو تست HTTP پارامتر query الزامی نداشتند و یک تست به خالی بودن جدول مشترک وابسته بود. تست‌ها اصلاح شدند؛ نتیجه اجرای نهایی جایگزین اتکا به این اجرای میانی خواهد شد.
- `artifacts/remediation/build-last-fixes.log`: ساخت میانی موفق با صفر هشدار و صفر خطا (۴۸٫۱۷ ثانیه) ثبت شده است؛ این نتیجه تأیید build پس از آخرین تغییر در حال انجام نیست.
- اجرای Host قبلی: از ۷۲ تست، ۷۱ موفق و یک case ناموفق ثبت شد؛ سناریوی زنده HTTP به cookie_not_found برخورد کرده و teardown نیز خطای ObjectDisposedException در logger داشت. اصلاح HTTPS و مالکیت logger پس از آن انجام شده؛ نتیجه اجرای مجدد هنوز معلق است.
- اجرای زنده Keycloak روی HTTPS هنوز نتیجه موفق تأییدشده ندارد؛ لاگ‌های تشخیصی یا اجرای قبلی جایگزین پذیرش این سناریو نیستند.
- بررسی تازه checkpoint: `dotnet build GovCloud.slnx --no-restore -warnaserror -m:1 -nr:false -p:UseSharedCompilation=false` موفق؛ صفر هشدار، صفر خطا، ۴۱٫۱۴ ثانیه.
- آزمون تازه Identity با `--no-build --no-restore`: موفق، ۲۲۳ از ۲۲۳، صفر skipped؛ شواهد: `artifacts/remediation/identity-checkpoint/identity-checkpoint.trx`.
- `dotnet format GovCloud.slnx --verify-no-changes --no-restore --verbosity minimal`: بررسی نهایی checkpoint موفق، exit code صفر و بدون تغییر لازم.
- SharedKernel پس از اصلاح مالکیت logger: ۱۳۶ از ۱۳۶ موفق؛ شش تست حساس WBS روی PostgreSQL واقعی پس از اصلاح AsTracking: ۶ از ۶ موفق. نتیجه اجرای کامل تازه Persistence هنوز ثبت نشده است.
- نتیجه نهایی کل تحویل: **PARTIALLY COMPLETE**؛ checkpoint مجاز است، اما موفقیت commit/push نتیجه آزمون یا آمادگی قطعی P081 محسوب نمی‌شود.

## بررسی امنیت و ایمنی تغییر

مرز احراز هویت و مجوز با نقش‌های محلی معتبر، MFA واقعی و محدوده‌های RLS تقویت شده است. تنظیمات RLS پارامتری و محلی به تراکنش‌اند. صف غیرفعال‌سازی و inbox رویدادها credential نگهداری نمی‌کنند. واکشی رویداد callback عمومی ایجاد نمی‌کند. شکست remote محلی‌بودن غیرفعال‌سازی را برنمی‌گرداند. انتشار outbox پیش از تأیید broker موفق علامت نمی‌خورد. تست‌ها به سرویس‌های disposable متصل می‌شوند و مجوز استقرار یا تغییر realm موجود استفاده نشده است.

## محدودیت‌ها و پیش‌نیازهای عملیاتی

- آمادگی قطعی شروع P081 هنوز تأیید نشده است: اجرای زنده Keycloak روی HTTPS، teardown میزبان پس از اصلاح logger بازند؛ build و ۲۲۳ آزمون Identity checkpoint موفق‌اند ولی جایگزین این دو اجرای باز نیستند. پس از عبور این موارد نیز ادامه P081 با «آمادگی تولید» یکسان نیست؛ گواهی اجباری پیش از بهره‌برداری و تعیین مرجع آن همچنان نیازمند تصمیم/اجرای انسانی است.
- realm موجود Keycloak باید آگاهانه به mapper و execution referenceهای AMR جدید به‌روزرسانی شود؛ import توسعه جایگزین migration خودکار realm موجود نیست. تا آن زمان API توکن فاقد شواهد MFA را رد می‌کند.
- Admin integration باید فعال و دارای مجوزهای حداقلی مستند، از جمله view-events و مدیریت لازم کاربران باشد. حالت غیرفعال موفقیت جعلی برنمی‌گرداند. مدت نگهداری رویداد Keycloak باید از طول قطعی polling بیشتر باشد؛ رویداد حذف‌شده از منبع قابل بازیابی ادعایی نیست.
- outbox پس از سقف تلاش موجود نیاز به بررسی و replay عملیاتی دارد. durable inbox عمومی هنوز موکول است؛ مصرف‌کننده پایان قرارداد idempotent است. binding باید پیش از انتشار تولیدی موجود باشد؛ پیام بی‌مسیر pending می‌ماند.
- اجرای محلی روی Windows انجام می‌شود. حذف وابستگی مسیر Windows از Migrator به معنی ادعای اجرای مجدد Linux CI نیست.
- Graphify MCP در دسترس نبود و CLI نصب‌شده با خطای uv trampoline/canonicalize شکست خورد. گزارش و گراف موجود و سپس منبع واقعی استفاده شد؛ نتیجه Graphify ساخته نشده است.
- skillها و specialistهای .NET نام‌برده در AGENTS در مسیرهای نصب بررسی‌شده موجود نبودند؛ slopwatch/crap-analysis اجراشده ادعا نمی‌شود. قواعد مخزن و بازبینی تخصصی مستقل منبع و تست جایگزین شواهد جعلی نشده‌اند.

## فایل‌ها

فهرست نهایی checkpoint نسبت به HEAD پیش از ثبت؛ M اصلاح، ?? افزوده و D حذف است. پوشه‌های محلی از پیش موجود .agents و graphify-out و artifactهای ignored عمداً در تحویل Git نیستند. تغییرات مکانیکی formatter و پیاده‌سازی قبلی P080 در همین فهرست آمده‌اند.

- `M` `G:/GTest/GCloud.Back/.gitattributes`
- `M` `G:/GTest/GCloud.Back/.github/workflows/ci.yml`
- `M` `G:/GTest/GCloud.Back/Directory.Build.props`
- `M` `G:/GTest/GCloud.Back/Directory.Packages.props`
- `M` `G:/GTest/GCloud.Back/GovCloud.slnx`
- `M` `G:/GTest/GCloud.Back/deploy/compose/keycloak/README.md`
- `M` `G:/GTest/GCloud.Back/deploy/compose/keycloak/import/govcloud-realm.json`
- `M` `G:/GTest/GCloud.Back/docs/adr/0001-dotnet-modular-monolith.md`
- `M` `G:/GTest/GCloud.Back/docs/configuration-flags.md`
- `M` `G:/GTest/GCloud.Back/docs/open-questions.md`
- `M` `G:/GTest/GCloud.Back/docs/ops/audit-retention.md`
- `M` `G:/GTest/GCloud.Back/pieces.md`
- `M` `G:/GTest/GCloud.Back/plan.md`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.Host/Composition/ContractEndedConsumer.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.Host/Composition/DependencyReadinessChecks.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.Host/Composition/GovCloudHealthCheckExtensions.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.Host/Composition/GovCloudMessagingExtensions.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.Host/Composition/LocalAccountJwtBearerEvents.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.Host/Composition/OutboxOptions.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.Host/Composition/OutboxPublisher.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.Host/GovCloud.Host.csproj`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.Host/Program.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.Migrator/GovCloud.Migrator.csproj`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.Migrator/ModuleRegistry.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.Migrator/Program.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Classification/RedactingLoggerProvider.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Classification/SensitiveFinancialFieldRedactionExtensions.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Messaging/OutboxMessage.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/ColumnDescriptionAttribute.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/Entity.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/EntityDescriptionAttribute.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/EntityDescriptionRules.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/EntityFramework/AuditorQuery.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/EntityFramework/DataDictionaryWriter.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/EntityFramework/GovCloudDbContext.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/EntityFramework/GovCloudModelBuilderExtensions.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/EntityFramework/GovCloudNaming.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/EntityFramework/InstantValueConverter.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/IModuleMigrations.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/ModuleMigrationPlan.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/PublishedFact.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/PublishedFactQuery.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/PublishedFactQueryExtensions.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/QueryFilterNames.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/Rls/RlsGucs.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/Rls/RlsSessionApplicator.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/Rls/RlsSessionContext.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Persistence/SchemaOrder.cs`
- `M` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/Time/WorkingCalendar.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Audit/GovCloud.Modules.Audit.Infrastructure/Persistence/NpgsqlAuditEventStore.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Application/AccountDeactivation/AccountDeactivationService.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Application/AccountDeactivation/IUserAccountDeactivationStore.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Application/Authorization/AuditorRlsSession.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Application/LoginAudit.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Application/UserAccountMapper.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Contracts/AuthenticatedAccount.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Contracts/AuthorizationSubject.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Domain/IdentityErrors.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/ContractorInvitationOptions.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/ContractorInvitationOptionsValidator.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/IdentityServiceCollectionExtensions.cs`
- `D` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Keycloak/NoOpKeycloakSessionRevoker.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/ConfiguredContractorInvitationGracePolicy.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/EfContractorInvitationStore.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/EfUserAccountDeactivationStore.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/LocalAccountBySubjectQuery.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/Migrations/20261124110613_InitialIdentity.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/Migrations/20261124115538_AddContractorInvitation.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/Migrations/20261128064014_AddIdentityPermissions.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/Migrations/20261128090932_AddRoleDelegation.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/Migrations/20261129064444_AddAdditionalAccessAndAuditorMission.cs`
- `M` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/RoleDefinitionByCodeQuery.cs`
- `M` `G:/GTest/GCloud.Back/tests/architecture/GovCloud.Architecture.Tests/PersistenceQuerySurfaceTests.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Host.IntegrationTests/Authentication/JwtAuthenticationTests.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Host.IntegrationTests/GovCloud.Host.IntegrationTests.csproj`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Host.IntegrationTests/Outbox/OutboxContainers.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Host.IntegrationTests/Outbox/OutboxPublisherTests.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Host.IntegrationTests/Outbox/OutboxRecordingConsumer.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/AuditMandatoryEventTests.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/ExtraAccessPersistenceTests.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/GovCloud.Persistence.IntegrationTests.csproj`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/Lab/LabDbContext.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/Lab/LabDbContextFactory.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/Lab/LabModuleMigrations.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/Lab/LabNote.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/LabPersistenceTests.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/LocalAccountBySubjectQueryTests.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/Migrations/20261124102122_InitialLab.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/Migrations/20261128104138_AddLabProjectRow.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/Migrations/20261129055138_AddLabProjectRowClassification.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/Migrations/LabDbContextModelSnapshot.cs`
- `M` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/PersistencePostgresFixture.cs`
- `M` `G:/GTest/GCloud.Back/tests/unit/GovCloud.Modules.Identity.Tests/GovcloudRealmMfaTests.cs`
- `M` `G:/GTest/GCloud.Back/tests/unit/GovCloud.Modules.Identity.Tests/KeycloakAdminClientTests.cs`
- `M` `G:/GTest/GCloud.Back/tests/unit/GovCloud.Modules.Identity.Tests/Usr03AccountDeactivationTests.cs`
- `M` `G:/GTest/GCloud.Back/tests/unit/GovCloud.SharedKernel.Tests/Persistence/EntityDescriptionRulesTests.cs`
- `M` `G:/GTest/GCloud.Back/tests/unit/GovCloud.SharedKernel.Tests/Persistence/ModuleMigrationPlanTests.cs`
- `M` `G:/GTest/GCloud.Back/tests/unit/GovCloud.SharedKernel.Tests/Persistence/PublishedFactQueryTests.cs`
- `M` `G:/GTest/GCloud.Back/tests/unit/GovCloud.SharedKernel.Tests/Persistence/RlsSessionTests.cs`
- `M` `G:/GTest/GCloud.Back/tests/unit/GovCloud.SharedKernel.Tests/Time/WorkingCalendarTests.cs`
- `??` `G:/GTest/GCloud.Back/ResumeFromHere.md`
- `??` `G:/GTest/GCloud.Back/docs/adr/0006-identity-security-completion.md`
- `??` `G:/GTest/GCloud.Back/docs/adr/0007-temporal-concurrency-safety.md`
- `??` `G:/GTest/GCloud.Back/docs/adr/0008-native-rabbitmq-outbox.md`
- `??` `G:/GTest/GCloud.Back/docs/adr/0009-wbs-program-rls.md`
- `??` `G:/GTest/GCloud.Back/docs/data-dictionary/coding.md`
- `??` `G:/GTest/GCloud.Back/docs/data-dictionary/identity-security.md`
- `??` `G:/GTest/GCloud.Back/docs/reviews/2026-12-01-independent-verification.md`
- `??` `G:/GTest/GCloud.Back/docs/reviews/2026-12-01-remediation-and-p080.md`
- `??` `G:/GTest/GCloud.Back/global.json`
- `??` `G:/GTest/GCloud.Back/src/GovCloud.AuditChainVerify/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/src/GovCloud.Host/Composition/CodingEndpoints.cs`
- `??` `G:/GTest/GCloud.Back/src/GovCloud.Host/Composition/RabbitMqOutboxTransport.cs`
- `??` `G:/GTest/GCloud.Back/src/GovCloud.Host/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/src/GovCloud.Ingestion.Worker/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/src/GovCloud.Migrator/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/src/GovCloud.SharedKernel/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/src/modules/Audit/GovCloud.Modules.Audit.Application/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/src/modules/Audit/GovCloud.Modules.Audit.Contracts/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/src/modules/Audit/GovCloud.Modules.Audit.Domain/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/src/modules/Audit/GovCloud.Modules.Audit.Infrastructure/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Application/CodingAuditHelper.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Application/CodingCommands.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Application/CodingMappers.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Application/CodingTreeOptions.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Application/CodingTreeOptionsValidator.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Application/GovCloud.Modules.Coding.Application.csproj`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Application/ICodingStore.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Application/IWbsLevelService.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Application/IWbsNodeService.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Application/UnconfiguredCodingStore.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Application/WbsLevelService.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Application/WbsNodeService.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Application/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Contracts/GovCloud.Modules.Coding.Contracts.csproj`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Contracts/WbsLevelView.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Contracts/WbsNodeView.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Contracts/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Domain/CodingErrors.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Domain/GovCloud.Modules.Coding.Domain.csproj`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Domain/WbsLevelCatalog.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Domain/WbsLevelDefinition.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Domain/WbsNode.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Domain/WellKnownWbsLevelCodes.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Domain/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/CodingServiceCollectionExtensions.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/GovCloud.Modules.Coding.Infrastructure.csproj`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/Persistence/CodingDbContext.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/Persistence/CodingDbContextFactory.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/Persistence/CodingModuleMigrations.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/Persistence/EfCodingStore.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/Persistence/Migrations/20261201043746_InitialCoding.Designer.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/Persistence/Migrations/20261201043746_InitialCoding.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/Persistence/Migrations/20261201100000_AddProgramScopeRls.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/Persistence/Migrations/20261201101000_ProtectWbsLevelReferences.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/Persistence/Migrations/CodingDbContextModelSnapshot.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/Persistence/WbsLevelSeeder.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Coding/GovCloud.Modules.Coding.Infrastructure/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Application/AccountDeactivation/IKeycloakRevocationQueue.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Application/AccountDeactivation/KeycloakRevocationProcessor.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Application/Authorization/AuthorizationRlsScopes.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Application/Mfa/MfaTokenEvidence.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Application/SecurityEvents/KeycloakSecurityEvents.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Application/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Contracts/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Domain/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Keycloak/IdentitySecurityWorker.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Keycloak/KeycloakAdminSecurityEventSource.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Keycloak/UnavailableKeycloakSessionRevoker.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/Migrations/20261201090000_AddIdentitySecurityRecovery.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/NpgsqlKeycloakRevocationQueue.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/Persistence/NpgsqlKeycloakSecurityEventInbox.cs`
- `??` `G:/GTest/GCloud.Back/src/modules/Identity/GovCloud.Modules.Identity.Infrastructure/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/tests/architecture/GovCloud.Architecture.Tests/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Host.IntegrationTests/Authentication/KeycloakSecurityLiveTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Host.IntegrationTests/CodingEndpointsTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Host.IntegrationTests/HealthResponseRedactionTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Host.IntegrationTests/Outbox/ContractEndedConsumerTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Host.IntegrationTests/Outbox/ContractEndedEnvelopeTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Host.IntegrationTests/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/CodingPersistenceTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/IdentitySecurityRecoveryPersistenceTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/LabTemporalPersistenceTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/Migrations/20261201094554_EnforceSinglePublishedCorrection.Designer.cs`
- `??` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/Migrations/20261201094554_EnforceSinglePublishedCorrection.cs`
- `??` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/PublishedFactModelTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/WbsProgramScopeTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/integration/GovCloud.Persistence.IntegrationTests/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/tests/unit/GovCloud.Modules.Audit.Tests/AuditTransactionIsolationTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/unit/GovCloud.Modules.Audit.Tests/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/tests/unit/GovCloud.Modules.Coding.Tests/GovCloud.Modules.Coding.Tests.csproj`
- `??` `G:/GTest/GCloud.Back/tests/unit/GovCloud.Modules.Coding.Tests/WbsLevelDefinitionTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/unit/GovCloud.Modules.Coding.Tests/WbsNodeTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/unit/GovCloud.Modules.Coding.Tests/WbsServiceTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/unit/GovCloud.Modules.Coding.Tests/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/tests/unit/GovCloud.Modules.Identity.Tests/AuthorizationRlsScopesTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/unit/GovCloud.Modules.Identity.Tests/KeycloakRevocationProcessorTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/unit/GovCloud.Modules.Identity.Tests/KeycloakSecurityEventTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/unit/GovCloud.Modules.Identity.Tests/MfaTokenEvidenceTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/unit/GovCloud.Modules.Identity.Tests/packages.lock.json`
- `??` `G:/GTest/GCloud.Back/tests/unit/GovCloud.SharedKernel.Tests/Classification/RedactingLoggerProviderOwnershipTests.cs`
- `??` `G:/GTest/GCloud.Back/tests/unit/GovCloud.SharedKernel.Tests/packages.lock.json`
