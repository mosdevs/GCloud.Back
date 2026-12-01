# گزارش بررسی مستقل مراحل تیک‌خورده

تاریخ: ۲۰۲۶-۱۲-۰۱ — مخزن: `G:\GTest\GCloud.Back`

## نتیجه

وضعیت تأیید مستقل: **PARTIALLY COMPLETE**. ساخت راهکار موفق است و تست‌های واحد و معماری سبز هستند؛ تأیید کامل مراحل ۰ تا ۷ با شواهد فعلی ممکن نیست. کنترل format شکست خورد، تست‌های یکپارچه با موانع محیطی مواجه شدند و بازبینی منبع چند شکاف واقعی در تحویل مراحل قبلی نشان داد.

این گزارش ممیزی تغییرناپذیر یا گواهی امنیتی نیست. یافته‌های منبع با اجرای موفق سناریوی یکپارچه یا اثبات بهره‌برداری یکسان نیستند. موارد بازتولیدنشده در ادامه صریحاً مشخص شده‌اند.

## دامنه و منابع

- `G:\GTest\GCloud.Back\AGENTS.md`: قواعد کیفیت، امنیت و گزارش.
- `G:\GTest\GCloud.Back\plan.md`: مراحل تکمیل‌شده ۰ تا ۷ و معیارهای پذیرش؛ مراحل آتی فقط برای بررسی وابستگی‌ها و تعویق‌های مصوب.
- `G:\GTest\GCloud.Back\pieces.md`: چهل تکه تیک‌خورده P001–P072؛ نخستین تکه باز P080 است.
- `G:\GTest\requirements.pdf`: سند اصلی ۲۸صفحه‌ای، ویرایش ۰٫۱. فایل در پوشه والد مخزن قرار دارد. متن آن استخراج شد و صفحات امنیت و الزامات غیرکارکردی نیز به‌صورت تصویر بررسی شدند.
- کد SharedKernel، Host، Identity، Audit، مهاجرت‌ها، تست‌ها، CI، Compose، ADRها و مستندات عملیات.
- HEAD هنگام بررسی: `46d1fb7`؛ بررسی روی working tree موجود انجام شد، نه یک checkout تمیز.

پیش از شروع، تغییرات ثبت‌نشده Coding/P080 در هفت فایل tracked و چند مسیر جدید وجود داشت. آن تغییرات حفظ شدند. این بررسی هیچ کد، تنظیم امنیتی، تست، تیک برنامه یا تاریخچه Git را تغییر نداده است. این گزارش تنها فایل مستند جدید این بررسی است.

## اجرای واقعی بررسی‌ها

| فرمان | نتیجه واقعی |
|---|---|
| `dotnet --info` | SDK 10.0.402؛ runtime 10.0.13؛ Windows x64 |
| `dotnet build GovCloud.slnx --no-restore -warnaserror` | موفق؛ صفر warning و صفر error؛ 22.45 ثانیه |
| `dotnet test GovCloud.slnx --no-build --logger trx --results-directory artifacts/independent-audit/test-results --verbosity minimal` | ناموفق؛ مجموع 458؛ passed=386، failed=72، skipped=0 |
| `dotnet format GovCloud.slnx --verify-no-changes --no-restore --verbosity minimal` | ناموفق؛ ایرادهای formatting، encoding و پایان خط |
| اجرای format با همان گزینه‌های بررسی و `--report artifacts/independent-audit/format-report.json --verbosity quiet` | گزارش ماشینی تولید شد؛ 74 فایل؛ بررسی برای ثبت شواهد تکرار شد، بدون اعمال اصلاح |
| `dotnet list GovCloud.slnx package --vulnerable --include-transitive --format json --no-restore` | قابل تکمیل نبود؛ دسترسی به `C:\Users\Rivas\AppData\Roaming\NuGet\NuGet.Config` رد شد؛ نتیجه سالم‌بودن بسته‌ها قابل ادعا نیست |
| `graphify --help` | ناموفق: `uv trampoline failed to canonicalize script path` |
| `git status --short` و `git diff --stat` | تغییرات موجود شناسایی و حفظ شد؛ commit/push/reset/deploy انجام نشد |

### تفکیک تست‌ها

| اسمبلی | کل | پاس | خطا |
|---|---:|---:|---:|
| GovCloud.SharedKernel.Tests | 122 | 122 | 0 |
| GovCloud.Modules.Identity.Tests | 183 | 183 | 0 |
| GovCloud.Modules.Audit.Tests | 34 | 34 | 0 |
| GovCloud.Architecture.Tests | 23 | 23 | 0 |
| GovCloud.Modules.Coding.Tests | 15 | 15 | 0 |
| GovCloud.Host.IntegrationTests | 43 | 9 | 34 |
| GovCloud.Persistence.IntegrationTests | 38 | 0 | 38 |
| مجموع | 458 | 386 | 72 |

۱۵ تست Coding متعلق به کار موجود P080 است؛ پاس‌شدن آن‌ها به معنی پذیرش یا تکمیل P080 نیست. تست‌های واحد و معماری مرتبط با مراحل ۰ تا ۷ در مجموع ۳۶۲ تست پاس دارند.

خطاهای Host شامل `Cannot open log for source '.NET Runtime'` و `Access is denied` هنگام نوشتن Windows Event Log و نیز خطای اتصال Testcontainers به Docker هستند. تست‌های persistence به fixture PostgreSQL وابسته‌اند و راه‌اندازی Docker شکست خورده است. این خطاها به معنی اثبات نقص رفتار کسب‌وکار در تمام ۷۲ سناریو نیستند؛ همچنین نمی‌توان آن‌ها را پاس یا پذیرش یکپارچه محسوب کرد.

گزارش format شامل ۴۴ فایل tracked و ۳۰ فایل غیرtracked است؛ همه خطاها ناشی از کار موجود P080 نیستند. تفکیک diagnosticها: `WHITESPACE=90`، `ENDOFLINE=4702`، `FINALNEWLINE=33`، `CHARSET=8`. بخشی از ایرادهای پایان خط به checkout ویندوز و `.editorconfig` مربوط است؛ ایراد indentation در فایل‌های قبلی و hardcode آزمون Linux نیز مستقل از این موضوع وجود دارد.

## یافته‌ها به ترتیب اهمیت

### F01 — P1 — نسخه تجاری MassTransit با هدف استقلال از مجوز خارجی نیازمند تعیین تکلیف است

`G:\GTest\GCloud.Back\Directory.Packages.props:6` و `:7` بسته‌های MassTransit و MassTransit.RabbitMQ را روی 9.3.0 قرار داده‌اند. مستند رسمی سازنده صریحاً می‌گوید نسخه ۹ به بعد به لایسنس و دسترسی به کلید آن در محیط اجرا، توسعه و CI نیاز دارد. این وضعیت با تصمیم استقلال از مجوز خارجی در مرحله ۰ و NFR-07 سازگار اعلام نشده و جایگزین اجرایی بدون آن مجوز نیز در این بررسی احراز نشد. وجود یک package سطح پایین RabbitMQ به‌تنهایی پیاده‌سازی جایگزین نیست.

مرجع بیرونی بررسی‌شده در همین نوبت: https://masstransit.massient.com/configuration/license و https://massient.com/ . الزام محصول: PDF صفحه ۲۵، NFR-07. این یک مغایرت وابستگی/طراحی است؛ تشخیص حقوقی قرارداد مشتری نیست. اصلاح باید با ADR و ارزیابی نسخه/جایگزین پشتیبانی‌شده انجام شود، نه downgrade بی‌بررسی.

### F02 — P1 — الزام MFA همه نقش‌های تأییدکننده در مسیر اجرایی کامل نشده است

فهرست نقش‌ها در `G:\GTest\GCloud.Back\src\modules\Identity\GovCloud.Modules.Identity.Domain\MfaRequirement.cs:8` وجود دارد، اما تنها فراخوانی‌های تولیدی همگام‌سازی MFA در `G:\GTest\GCloud.Back\src\modules\Identity\GovCloud.Modules.Identity.Application\ContractorInvitation\ContractorInvitationService.cs:37` و `:125` و برای دعوت پیمانکار است. `UserAccount.AssignRole` در `G:\GTest\GCloud.Back\src\modules\Identity\GovCloud.Modules.Identity.Domain\UserAccount.cs:106` نقش را بدون این الزام فعال می‌کند.

جریان Keycloak به attribute موسوم به `govcloud.mfa` متکی است (`G:\GTest\GCloud.Back\deploy\compose\keycloak\import\govcloud-realm.json:224`). مسیر JWT نیز پس از یافتن حساب فعال، مدرک MFA یا همگام‌سازی نقش را بررسی نمی‌کند (`G:\GTest\GCloud.Back\src\GovCloud.Host\Composition\LocalAccountJwtBearerEvents.cs:94`). بنابراین فقط داشتن لیست و تست تابع MFA، تأیید P055 برای همه نقش‌های در محدوده نیست. مسیر فعال‌سازی/ارتقای نقش باید تا تکمیل MFA fail-closed باشد. یافته منبع است؛ سناریوی ورود واقعی Keycloak این نوبت اجرا نشد. مرجع: SEC-01، PDF صفحه ۲۴.

### F03 — P1 — آزمون migrator روی runner لینوکس CI قابل یافتن نیست

`G:\GTest\GCloud.Back\tests\integration\GovCloud.Persistence.IntegrationTests\LabPersistenceTests.cs:170` مسیر `bin/Debug/net10.0/GovCloud.Migrator.exe` را hardcode کرده است، درحالی‌که `G:\GTest\GCloud.Back\.github\workflows\ci.yml:21` از `ubuntu-latest` استفاده می‌کند. apphost لینوکس پسوند exe ندارد؛ آزمون روی build Release نیز با مسیر Debug ناسازگار است. این یک نقص قابل اثبات از روی منبع در P015/P042 است؛ اجرای Linux CI در این نوبت انجام نشده است.

### F04 — P2 — دروازه format فعلاً سبز نیست

فرمان واقعی verify-no-changes شکست خورد. نمونه مستقل از P080: `G:\GTest\GCloud.Back\tests\unit\GovCloud.SharedKernel.Tests\Persistence\EntityDescriptionRulesTests.cs:8`. بنابراین معیار «همه quality gateها سبز» در وضعیت فعلی قابل تأیید نیست. فهرست دقیق فایل‌ها و diagnosticها در گزارش JSON موجود است. هیچ format خودکاری اعمال نشد.

### F05 — P2 — حذف منطقی بعدی، پاسخ تاریخی AsOf را تغییر می‌دهد

`G:\GTest\GCloud.Back\src\GovCloud.SharedKernel\Persistence\PublishedFactQueryExtensions.cs:7` فقط predicate تاریخچه را اضافه می‌کند؛ فیلتر سراسری `DeletedAt == null` در `G:\GTest\GCloud.Back\src\GovCloud.SharedKernel\Persistence\EntityFramework\GovCloudModelBuilderExtensions.cs:39` باقی می‌ماند. ردیفی که امروز حذف منطقی شود، از پاسخ عادی AsOf دیروز نیز حذف می‌شود. IncludeDeleted هم شرط زمانی حذف را اضافه نمی‌کند.

تست موجود `G:\GTest\GCloud.Back\tests\integration\GovCloud.Persistence.IntegrationTests\LabPersistenceTests.cs:58` حالت بعد از حذف را می‌سنجد، نه ثبات snapshot قبل از حذف. این شکاف در الگوی پایه P040/P041 و DB-04/RPT-05 است. فعلاً پیاده‌سازی PublishedFact مصرف‌کننده آزمایشی LabNote دارد؛ آسیب واقعی در داده عملیاتی احراز نشده است. بازتولید PostgreSQL به‌دلیل مانع Docker انجام نشد.

### F06 — P2 — الگوی اصلاحیه در برابر دو نویسنده هم‌زمان محافظت کامل ندارد

`G:\GTest\GCloud.Back\src\GovCloud.SharedKernel\Persistence\PublishedFact.cs:100` بازبودن نسخه قبلی را فقط در حافظه همان نمونه می‌سنجد. mapping نمونه در `G:\GTest\GCloud.Back\tests\integration\GovCloud.Persistence.IntegrationTests\Lab\LabDbContext.cs:21` و مهاجرت InitialLab، concurrency token یا uniqueness برای جانشین نسخه قبلی ندارند. دو context می‌توانند از یک prior باز، دو successor جاری بسازند. نیازمند کنترل اتمی/خوش‌بینانه در persistence و تست دو context است. یافته منبع، محدود به template فعلی؛ رقابت واقعی این نوبت اجرا نشد.

### F07 — P2 — ابطال نشست Keycloak پیش‌فرض no-op است و شکست آن retry واقعی ندارد

`G:\GTest\GCloud.Back\src\modules\Identity\GovCloud.Modules.Identity.Infrastructure\IdentityServiceCollectionExtensions.cs:79` در حالت غیرفعال یا BaseUrl خالی، NoOpKeycloakSessionRevoker ثبت می‌کند؛ `G:\GTest\GCloud.Back\docs\configuration-flags.md:27` هم صریحاً تکمیل‌نبودن revoke واقعی را بیان می‌کند. این تعویق برخلاف LDAP در plan برای P054 تصویب نشده است.

حتی در حالت فعال، `G:\GTest\GCloud.Back\src\modules\Identity\GovCloud.Modules.Identity.Application\AccountDeactivation\AccountDeactivationService.cs:68` شکست را با عبارت pending لاگ می‌کند و success برمی‌گرداند؛ صف/مصرف‌کننده retry برای آن پیدا نشد. فراخوانی دوباره نیز در `:35` روی حساب غیرفعال قبل از revoke متوقف می‌شود. رد درخواست بعدی در برنامه با وضعیت محلی برقرار است؛ این یافته به معنی ادامه دسترسی به همین API با حساب غیرفعال نیست. تحویل اضافی plan یعنی ابطال نشست هویت، کامل احراز نشده است.

### F08 — P2 — شکست واقعی گذرواژه و قفل حساب وارد زنجیره ممیزی نمی‌شود

در `G:\GTest\GCloud.Back\deploy\compose\keycloak\import\govcloud-realm.json:71` فقط listener مربوط به jboss-logging وجود دارد. `G:\GTest\GCloud.Back\src\modules\Identity\GovCloud.Modules.Identity.Application\LoginAudit.cs:10` صریحاً شکست گذرواژه Keycloak را خارج از مسیر خود می‌داند. `G:\GTest\GCloud.Back\src\GovCloud.Host\Composition\LocalAccountJwtBearerEvents.cs:20` نیز برای AuthenticationFailed فقط warning می‌نویسد.

ممیزی رد حساب محلی پس از JWT معتبر با ثبت شکست ورود پیش از صدور توکن متفاوت است. مسیر دریافت و ثبت durable رویدادهای ورود ناموفق/قفل Keycloak برای پذیرش مرحله ۵ و P071 پیدا نشد. مرجع: SEC-04 و دستورالعمل مرحله ۵.

### F09 — P2 — دسترسی موقت و مأموریت ممیز در مسیر runtime ترکیب نمی‌شوند

`G:\GTest\GCloud.Back\src\modules\Identity\GovCloud.Modules.Identity.Infrastructure\Persistence\LocalAccountBySubjectQuery.cs:24` فقط حساب و assignmentهای دائمی را می‌خواند. `G:\GTest\GCloud.Back\src\modules\Identity\GovCloud.Modules.Identity.Contracts\AuthorizationSubject.cs:20` صریحاً دسترسی اضافه را نمی‌آورد و مأموریت ممیز را false می‌گذارد. `AuthorizationSubjectComposer.Compose` در `G:\GTest\GCloud.Back\src\modules\Identity\GovCloud.Modules.Identity.Application\Authorization\AuthorizationSubjectComposer.cs:20` پیاده‌سازی شده، اما فراخوانی تولیدی ندارد؛ تست ExtraAccessPersistenceTests آن را دستی صدا می‌زند.

بنابراین مدل و آزمون جداگانه P063 حاضرند، ولی اثربخشی آن‌ها در درخواست واقعی کامل نیست. این شکاف عمدتاً به رد دسترسی معتبر منتهی می‌شود، نه اثبات افزایش غیرمجاز دسترسی. RLS هم در این نوبت به‌دلیل نبود PostgreSQL قابل اجرای مستقل نبود.

### F10 — P2 — مبدأ مدت نگهداری با NFR-09 متفاوت است

PDF صفحه ۲۵، NFR-09، بازیابی سوابق را حداقل ده سال **پس از پایان پروژه** می‌خواهد. `G:\GTest\GCloud.Back\docs\ops\audit-retention.md:11` ده سال از occurred_at را ملاک قرار داده و در `:21` به بعد فرآیند detach/drop را پس از آن مجاز می‌داند. چون قبل از drop آرشیو سرد گرفته می‌شود، این یافته اثبات نابودی داده نیست؛ تضمین نگهداری و بازیابی آرشیو تا مهلت پس از پایان پروژه ناقص است. مرحله ۷/P072 با این مغایرت مستندی کاملاً تأیید نمی‌شود.

### F11 — P2 — گراف وابستگی تکه‌ها بستن نسخه ۱ را به نسخه‌های بعد وابسته کرده است

`G:\GTest\GCloud.Back\pieces.md:752`، P265 را به P240 از نسخه ۳ وابسته می‌کند. P270 به P265 و P271 نیز در `:764` به P201 نسخه ۲ وابسته‌اند. این با دروازه انتشار نسخه ۱ پس از مرحله ۱۴ در `G:\GTest\GCloud.Back\plan.md:1288` سازگار نیست. وابستگی‌های انتشار باید به نسخه مورد انتشار مشروط شوند. این نقص برنامه‌ریزی مربوط به تکه‌های باز است، نه ادعای پیاده‌نشدن قابلیت تیک‌خورده.

### F12 — P2 — معیار بستن تکه امنیتی از دروازه مصوب ضعیف‌تر است

`G:\GTest\GCloud.Back\pieces.md:736` وجود برنامه رفع را برای یافته بحرانی کافی می‌شمارد؛ `G:\GTest\GCloud.Back\plan.md:1301` رفع یافته بحرانی و بالا را شرط انتشار می‌داند. معیار پذیرش همان plan در `:1321` نیز فقط بحرانی را ذکر می‌کند. لازم است این بندها با الزام قوی‌تر و قاعده تأیید صریح ریسک در AGENTS هم‌تراز شوند. وجود برنامه رفع به‌تنهایی مجوز اعلام پذیرش کامل نیست. مربوط به دروازه آتی انتشار است.

### F13 — P2 — شرط گواهی امنیتی پیش از بهره‌برداری باید در gate نهایی صریح باشد

مقدمه بخش ۱۲ در PDF صفحه ۲۴، گواهی ارزیابی امنیتی از مرجع ذی‌صلاح پیش از بهره‌برداری را لازم می‌داند؛ پرسش باز درباره نوع گواهی و مرجع است. `G:\GTest\GCloud.Back\docs\open-questions.md:20` آن را به گسترش احتمالی checklist تعبیر کرده و پذیرش مرحله ۲۶ gate صریح دریافت گواهی/رفع مانع ندارد. این موضوع مانع توسعه مراحل فعلی نیست؛ نباید در زمان بهره‌برداری به‌طور ضمنی ساقط شود.

### R01 — ریسک نهفته، بازتولیدنشده — زنجیره ممیزی با تراکنش RepeatableRead

`G:\GTest\GCloud.Back\src\modules\Audit\GovCloud.Modules.Audit.Infrastructure\Persistence\NpgsqlAuditEventStore.cs:51` تراکنش caller را بدون محدودکردن isolation می‌پذیرد. در `:168` پیش از advisory lock کوئری اجرا می‌شود و پس از lock نوک زنجیره خوانده می‌شود. در RepeatableRead احتمال باقی‌ماندن snapshot قدیمی و ایجاد دو پیوند به predecessor یکسان وجود دارد. callerهای تولیدی مشاهده‌شده ReadCommitted هستند؛ در نتیجه این مورد ریسک قرارداد برای مصرف‌کننده آینده است، نه خرابی مشاهده‌شده در مسیر فعلی. نیازمند رد isolation ناسازگار یا تست رقابت با PostgreSQL است.

کاندیدای خطای تقویم کاری در DST تاریخی نیز در بازبینی مطرح شد، اما چون بازتولید نشده، به‌عنوان یافته قطعی شمارش نشده است.

## وضعیت پذیرش مستقل هر مرحله

| مرحله / تکه‌ها | شواهد موجود | نتیجه مستقل |
|---|---|---|
| ۰ / P001–P005 | ADRها، پرسش‌ها و پرچم‌ها وجود دارند؛ انتخاب .NET در PDF مجاز است | نیازمند تعیین تکلیف F01؛ سایر تصمیم‌ها از نظر مستندات قابل ردیابی‌اند |
| ۱ / P010–P016 | build و 23 تست معماری پاس؛ تست‌ها و CI واقعی وجود دارند | کامل تأیید نشد؛ format ناموفق، F03 و audit بسته‌ها مسدود |
| ۲ / P020–P024 | Compose pin، healthcheck، شبکه داخلی، WAL و مستند تمرین بازیابی وجود دارند | بررسی ایستای فایل‌ها انجام شد؛ اجرای تازه زیرساخت/بازیابی/سلامت قابل تأیید نبود |
| ۳ / P030–P034 | تست‌های SharedKernel پاس؛ outbox و تست‌های واقعی RabbitMQ/PostgreSQL موجودند | بخش واحد تأیید شد؛ اجرای broker/outbox یکپارچه مسدود |
| ۴ / P040–P043 | الگوی تاریخچه، migrator و فرهنگ داده وجود دارند | کامل تأیید نشد؛ F03، F05 و F06 |
| ۵ / P050–P056 | 183 تست واحد Identity پاس؛ JWT، دعوت و قطع محلی پیاده‌اند | کامل تأیید نشد؛ F02، F07 و F08؛ Keycloak واقعی اجرا نشد |
| ۶ / P060–P063 | مدل تصمیم دسترسی، RLS و تست‌های نشت داده وجود دارند | کامل تأیید نشد؛ F09 و اجرای RLS مسدود |
| ۷ / P070–P072 | 34 تست واحد Audit پاس؛ درج هم‌تراکنش، زنجیره و صف SIEM وجود دارند | کامل تأیید نشد؛ F08، F10 و اجرای PostgreSQL مسدود؛ R01 ریسک نهفته است |

مستندات قبلی در `G:\GTest\GCloud.Back\docs\ops\backup.md` و `G:\GTest\GCloud.Back\docs\ops\sec12-db-exposure.md` خروجی‌های تاریخ‌دار تمرین‌های قبلی را ثبت کرده‌اند. آن‌ها شواهد مستندی هستند؛ در این بررسی دوباره اجرا نشده‌اند. ادعای موفقیت یا شکست اجرای تاریخی از روی این نوبت ممکن نیست.

## تعویق‌های مصوب که ایراد تکمیل محسوب نشده‌اند

- LDAP تا اعلام قرارداد و محیط آزمون کارفرما؛ درگاه خاموش و fail-closed.
- امضای دیجیتال تا مرحله مربوط و پاسخ کارفرما.
- اتصال endpoint واقعی SIEM کارفرما و آزمون عملیاتی آن تا مرحله ۲۶؛ درگاه فایل و retry محلی از آن جدا هستند.
- PITR واقعی به زمان انتخابی، RPO/RTO اندازه‌گیری‌شده، بار ۱۰۰ کاربر و گواهی پیش از بهره‌برداری در مراحل انتشار.
- اجرای تفویض تا مرحله ۹ و ناشر واقعی ContractEnded تا مرحله ۱۷.

## ابزارها، محدودیت‌ها و شواهد ذخیره‌شده

Graphify MCP در ابزارهای موجود نبود و CLI نیز خطا داد. خروجی موجود `graphify-out/GRAPH_REPORT.md` و گره‌ها/یال‌های `graphify-out/graph.json` برای یافتن مسیرها استفاده و یافته‌ها در فایل اصلی بررسی شدند؛ تازگی کامل گراف یا اجرای زنده recall/remember ادعا نمی‌شود.

مهارت PDF پیش از استخراج خوانده شد. مهارت‌های تخصصی مورد اشاره AGENTS برای .NET، از جمله csharp-coding-standards، efcore-patterns و testcontainers، در مسیرهای نصب بررسی‌شده موجود نبودند؛ نام یا اجرای آن‌ها جعل نشده است. مرور مستندات و پایه با effort=medium به بازبین‌های جدا سپرده شد؛ مرور امنیتی حساس با effort=xhigh انجام شد.

شواهد محلی در `G:\GTest\GCloud.Back\artifacts\independent-audit\` قرار دارند: نتایج TRX، گزارش JSON و log مربوط به format، متن استخراج‌شده PDF و تصاویر صفحات منتخب. این مسیر توسط Git نادیده گرفته می‌شود. build/testهای این نوبت از assets موجود و بدون restore تازه استفاده کرده‌اند؛ ساخت از صفر با restore و CI ابری تأیید نشده است. هیچ تست یا کنترل امنیتی برای سبزشدن تغییر یا دور زده نشد.

## ترتیب پیشنهادی پیش از اتکا به تیک‌های قبلی

۱. تعیین تکلیف مجوز MassTransit و تکمیل مسیر MFA، بدون تغییر خودسرانه طراحی مصوب.
۲. رفع نقص portability آزمون migrator و پاک‌کردن خطاهای format در یک تغییر مشخص و قابل بازبینی.
۳. اجرای دوباره تست‌های یکپارچه با Docker/PostgreSQL/RabbitMQ و محیط مجاز logging؛ اجرای جداگانه Keycloak/MFA و revoke واقعی.
۴. اصلاح temporal deletion و رقابت اصلاحیه همراه تست دو context؛ وصل‌کردن رویداد امنیتی Keycloak و subject دسترسی runtime.
۵. هم‌ترازکردن retention و وابستگی‌ها/معیارهای انتشار؛ سپس تصمیم درباره پذیرش مجدد مراحل و ادامه P080.

تیک‌های plan/pieces در این بررسی دست‌کاری نشده‌اند. هیچ commit، push، merge یا deploy انجام نشده است.
