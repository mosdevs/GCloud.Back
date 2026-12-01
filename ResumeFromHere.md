# Resume from this checkpoint — 2026-12-01

## درخواست و وضعیت واقعی

کاربر پس از درخواست اصلاح یافته‌های ممیزی مستقل، اجرای تست‌ها و آماده‌سازی ادامه از P081، صریحاً خواست تغییرات فعلی کامیت و پوش شوند چون آفلاین می‌شود. این فایل برای ادامه دقیق همان کار است.

**وضعیت: PARTIALLY COMPLETE؛ checkpoint قابل ادامه، نه تأیید کامل P080 یا آمادگی تولید.** پیاده‌سازی P080 و اصلاحات زیر موجودند. ساخت نهایی و ۲۲۳ تست Identity سبز هستند؛ تأیید نهایی تست زنده Keycloak با HTTPS و اجرای مجدد Host پس از اصلاح مالکیت logger هنوز باقی است. P080، P081 و مرحله ۸ نباید صرفاً به دلیل این کامیت تیک بخورند. P081 هنوز پیاده‌سازی نشده است.

مجوز همین درخواست شامل commit و push تغییرات این نوبت است؛ شامل deploy، تغییر realm موجود، عملیات تخریبی یا دستکاری سرویس‌های توسعه نیست. نتیجه واقعی کامیت/پوش و شناسه کامیت در پاسخ نهایی همین نوبت گزارش می‌شود؛ شناسه خود این کامیت را نمی‌توان پیشاپیش داخل محتوای آن نوشت.

## مخزن و منابع حقیقت

- ریشه: `G:\GTest\GCloud.Back`؛ PowerShell روی Windows؛ منطقه زمانی کاربر Asia/Tehran.
- شاخه در زمان تهیه: `main`؛ upstream: `origin/main`؛ remote: `https://github.com/mosdevs/GCloud.Back.git`.
- HEAD پیش از checkpoint: `46d1fb7` — پایان مرحله ۷ / P072.
- ابتدا `AGENTS.md` را کامل بخوان؛ سپس `plan.md` و محدوده مرتبط `pieces.md`؛ اولویت محصول: requirements.pdf > plan.md > AGENTS.md. کیفیت و صداقت تکمیل مطابق AGENTS الزامی است.
- PDF واقعی: `G:\GTest\requirements.pdf`، ۲۸ صفحه؛ قبلاً مستقلاً استخراج/بررسی شده است. گزارش پایه: `docs/reviews/2026-12-01-independent-verification.md`؛ آن را تاریخچه ممیزی اولیه بدان، نه وضعیت نهایی اصلاحات.
- گزارش اصلاحات و فایل‌های تغییرکرده: `docs/reviews/2026-12-01-remediation-and-p080.md`؛ ADRهای 0006، 0007، 0008 و 0009 را بخوان.
- ترجیح کاربر: کار روتین medium؛ فقط کار حساس، پیچیده و حیاتی xhigh. درخواست قبلی ادامه از نخستین تکه ناتمام بود؛ اکنون ابتدا دروازه‌های باقی‌مانده همین checkpoint را ببند، سپس P081.

## آنچه پیاده شده است

| یافته / محدوده | تغییر موجود |
| --- | --- |
| F01، NFR-07، ADR0008 | حذف MassTransit9 تجاری؛ RabbitMQ.Client موجود با publish confirm، mandatory، پیام persistent، manual ack، پیام نامعتبر در DLQ و مصرف idempotent پایان قرارداد |
| F02، MFA، ADR0006 | الزام issuer-signed AMR شامل pwd و otp در API برای نقش‌های مؤثر حفاظت‌شده؛ attribute/role/ACR تنها کافی نیست |
| F03 | Migrator از DLL با dotnet، configuration/framework واقعی تست، خروجی async و timeout؛ حذف فرض Windows/Debug/exe |
| F04 | formatter راهکار و قرارداد CRLF فایل‌های C#؛ تعداد زیادی تغییر کوچک صرفاً مکانیکی است |
| F05/F06، ADR0007 | AsOf تاریخی با DeletedAt و حفظ فیلتر مجوز؛ RecordedTo concurrency token و unique successor برای اصلاحیه منتشرشده |
| F07، USR-03 | حذف revoker موفقِ بی‌اثر؛ صف durable هم‌تراکنش با غیرفعال‌سازی، lease/retry و pending صریح در خطای remote |
| F08، P071 | polling احرازشده Admin events واقعی Keycloak؛ pagination محدود، fixed window، checkpoint، dedup inbox و ممیزی اتمیک بدون جزئیات حساس |
| F09، P063 | اعمال grant موقت معتبر و مأموریت جاری ممیز در lookup واقعی هر درخواست و محدوده RLS |
| F10 | نگهداری حداقل ۱۰ سال پس از پایان پروژه؛ پایان نامعلوم یعنی نگهداری؛ پارتیشن مشترک تابع دیرترین موعد |
| F11/F12/F13 | اصلاح وابستگی نسخه‌ها؛ high/critical فقط رفع یا پذیرش ریسک صریح انسان؛ گواهی امنیتی قبل بهره‌برداری یک blocker واقعی |
| R01 | زنجیره ممیزی فقط در ReadCommitted؛ رد isolation نامناسب پیش از مصرف اتصال |
| P080، ADR0009 | چهار لایه Coding، سطح و گره WBS از داده، پنج سطح seed، CRUD، اعتبارسنجی، ممیزی، migration و فرهنگ داده |
| WBS امنیت/رقابت | allowed_programs مستقل از زیرپروژه؛ طبقه‌بندی restrictive؛ guard پایگاه برای ارجاع RLS-hidden؛ قفل والد، seed والد-اول و تراکنش اتمیک؛ رد RR/Serializable |
| تقویم | محاسبه روز کاری با تاریخ مدنی شمسی؛ رفع تکرار روز در پایان DST تاریخی ایران |
| ابزار/بسته | SDK10.0.402 در global.json، ۲۴ lockfile و locked restore در CI |
| health | حذف جزئیات exception از health عمومی با پیام امن؛ تست timeout و عدم نشت |
| logger | رعایت مالکیت DI: provider از نوع ImplementationInstance متعلق به wrapper نیست؛ factory/type متعلق به wrapper است؛ constructor عمومی قبلی حفظ شده؛ سه تست مالکیت اضافه شد |

تغییرات ثبت‌نشده P080 از قبل در working tree بودند و در این کار تکمیل/بازبینی شدند؛ بازنویسی نشده‌اند. `.agents/` و `graphify-out/` از قبل untracked بودند، باید محلی حفظ شوند و داخل checkpoint عمداً stage نشوند. artifacts نیز ignored هستند و با پوش منتقل نمی‌شوند.

## مهم‌ترین نقطه ناتمام: Keycloak واقعی

فایل: `tests/integration/GovCloud.Host.IntegrationTests/Authentication/KeycloakSecurityLiveTests.cs`.

1. اجرای قبلی HTTP از fixture با `400 cookie_not_found` قبل از تکمیل OTP شکست خورد. منبع رسمی Keycloak26.8.2 بررسی شد: localhost HTTP از دید سرور secure است ولی CookieContainer دات‌نت cookie دارای Secure را روی HTTP ارسال نمی‌کند. این نتیجه را با موفقیت MFA اشتباه نگیر.
2. fixture اکنون فقط HTTPS روی 8443 دارد، با گواهی ephemeral RSA2048 و SAN localhost/127.0.0.1/::1، pin دقیق SHA256، کنترل نام و اعتبار، کلید موقت در حافظه و دسترسی فایل container محدود. callback پذیرش همه certificateها وجود ندارد. این نسخه هنوز runtime اجرا نشده است.
3. تست واقعی باید password-only را رد کند، TOTP با HMACSHA256 ثبت/مصرف کند، code+PKCE را مبادله کند، JWT واقعی را با امضا/issuer/audience بررسی کند، sub صحیح و AMR pwd+otp را ببیند، LOGIN_ERROR را از event source واقعی بخواند و sessionهای کاربر را با revoker واقعی حذف کند.
4. آخرین خطای compile فقط جاافتادن CancellationToken در فراخوانی revoker بود؛ در checkpoint به `CancellationToken.None` اصلاح شده و ساخت کل راهکار پس از آن سبز است.
5. fresh realm قبلاً scopeهای استاندارد را reference می‌کرد ولی تعریف نمی‌کرد. اکنون تمام ۸ scope، mapper واقعی subject/auth_time/profile/email/roles و kc-admin-api تعریف شده‌اند. Keycloak26.8.2 Admin REST هم scope و هم audience محاسبه‌شده می‌خواهد؛ mapper رسمی اضافه شده است.
6. فقط client ادمین scope پیش‌فرض kc-admin-api دارد؛ همه fullScopeAllowed=false؛ scope نقش‌های realm-management فقط manage-users/view-events است. **این role scope خودکار به service account نقش نمی‌دهد.** fixture و اپراتور باید نقش حداقلی لازم را صریح grant کنند. سه تست config جدید در اجرای ۲۲۳تایی Identity پاس شده‌اند.
7. flow موجود را بی‌دلیل تغییر نده: userSetupAllowed=false در JSON execution به‌خودی‌خود ایراد نیست؛ رفتار factory رسمی بررسی شده است. ثبت OTP از لینک واقعی mode-manual، origin ثابت، CSRF/form واقعی و redirect محدود استفاده می‌کند.
8. collection این تست DisableParallelization=true است تا همزمان با containerهای Host اجرا نشود. timeout startup هشت دقیقه و heap64–512MB است؛ image با digest پین شده:
   `quay.io/keycloak/keycloak:26.8.2@sha256:7e66a96e4739239070aeaf72e4c5decf0f7f682cfc725b9f7ea2b336eaba38b3`

برای realm موجود import یا reset خودکار انجام نده. مراحل غیرتخریبی در `deploy/compose/keycloak/README.md` و ADR0006 آمده است. تست باید فقط container و realm disposable خودش را بسازد. HTML، secret TOTP، token و credentialها را در log نریز.

## شواهد اجراشده؛ نتیجه‌ها را با هم جمع نکن

| اجرا | نتیجه واقعی و دامنه |
| --- | --- |
| build نهایی checkpoint | `dotnet build GovCloud.slnx --no-restore -warnaserror -m:1 -nr:false -p:UseSharedCompilation=false`؛ موفق، صفر هشدار/خطا، 41.14s؛ پس از همه تغییرات realm و اصلاح CancellationToken |
| Identity نهایی checkpoint | `dotnet test tests/unit/GovCloud.Modules.Identity.Tests/GovCloud.Modules.Identity.Tests.csproj --no-build --no-restore`؛ 223/223 پاس، صفر skipped؛ شامل سه Fact جدید scopeها |
| SharedKernel پس از logger fix | 136/136 پاس، صفر skipped؛ `artifacts/remediation/shared-kernel-final/` |
| WBS guard واقعی PostgreSQL | 6/6 پاس؛ `artifacts/remediation/wbs-final/`؛ شامل دو ترتیب رقابت درج/حذف و رد RR/Serializable. تست حذف اکنون AsTracking و SaveChanges==1 دارد |
| اجرای عمومی قبلی | 556 مورد:552 پاس/4 شکست؛ Architecture23، Identity220، Shared133، Audit40، Coding15 سبز؛ Host67/69، Persistence54/56. این اجرای قدیمی gate نهایی نیست؛ شکست‌های آن بعداً اصلاح/تفکیک شده‌اند |
| Host اجرای بعدی | 71/72 پاس؛ تنها test case ناموفق Keycloak روی HTTP بود. افزون بر آن teardown logger خطای EventLogInternal disposed داشت؛ اصلاح مالکیت logger بعد از این اجرا اعمال شده، اجرای مجدد Host لازم است |
| health | سه تست مستقیم redaction و تست HTTP موجود در اجرای elevated Host پاس شدند؛ اجرای sandbox قبلی تست HTTP به مجوز Windows EventLog برخورد کرده بود |
| Restore | locked restore موفق؛ dependency جدیدی بعد از audit بسته‌ها اضافه نشده است |
| NuGet audit | `dotnet list GovCloud.slnx package --vulnerable --include-transitive --format json --no-restore` موفق؛ ۲۴ پروژه و صفر آسیب‌پذیری گزارش‌شده در زمان بررسی؛ `artifacts/remediation/package-audit.json` |
| format نهایی checkpoint | `dotnet format GovCloud.slnx --verify-no-changes --no-restore --verbosity minimal`؛ موفق، exit code صفر، بدون تغییر لازم |

TRX نهایی Identity: `artifacts/remediation/identity-checkpoint/identity-checkpoint.trx`.
شواهد دیگر: `artifacts/remediation/final-tests/`، `host-final/`، `keycloak-final/`، `keycloak-diagnostic/` و `artifacts/independent-audit/`. این‌ها محلی‌اند و داخل Git نیستند؛ روی سیستم جدید اجرای دوباره لازم است. تعداد موفقیت اجرای کامل جدید را پیشاپیش ادعا نکن؛ ۵۶۵ فقط تعداد مورد انتظار بر اساس جمع suiteهای فعلی است، نه نتیجه تأییدشده.

## ترتیب ادامه بعد از آنلاین‌شدن

1. `git status --short` و HEAD را بخوان؛ تغییرات تازه کاربر را حفظ کن. گزارش نهایی checkpoint و همین فایل را بخوان؛ مراحل موفق بدون دلیل تکرار نشوند.
2. نتیجه نهایی format در گزارش را ببین. اگر تغییر جدید یا شکست formatter باقی بود، فقط همان را اصلاح کن؛ سپس build با warnaserror. Identity223 و Shared136 فعلاً سبز هستند.
3. Host را بدون case سنگین Keycloak اجرا کن تا ۷۱ case و teardown پس از logger ownership fix تأیید شود:

   ```powershell
   dotnet test tests/integration/GovCloud.Host.IntegrationTests/GovCloud.Host.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName!~KeycloakSecurityLiveTests' --logger 'trx;LogFileName=host-resume.trx' --results-directory artifacts/remediation/host-resume
   ```

4. تست زنده جدید HTTPS را جدا اجرا کن. اگر شکست خورد، از diagnostic محدود و منبع رسمی همان نسخه برای رفع علت استفاده کن؛ assertionهای امنیتی را ضعیف نکن:

   ```powershell
   dotnet test tests/integration/GovCloud.Host.IntegrationTests/GovCloud.Host.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~KeycloakSecurityLiveTests' --logger 'trx;LogFileName=keycloak-https.trx' --results-directory artifacts/remediation/keycloak-https
   ```

5. Persistence کامل را پس از اصلاح تست رقابت دوباره اجرا کن تا suite56/56 یک‌جا تأیید شود؛ شش تست حساس WBS قبلاً پاس شده‌اند. در صورت تغییر کد، suiteهای مرتبط را نیز مجدداً بررسی کن. locked restore/audit بدون تغییر dependency یا دلیل زمانی لازم نیست دوباره صرفاً برای بازتولید مدرک اجرا شوند.
6. diff نهایی، امنیت و همخوانی plan/requirements را مستقل بازبینی کن. نتیجه‌ها و محدودیت‌ها را در گزارش بنویس. تنها اگر همه gateهای لازم سبز شدند و تحویل مربوط پوش شد، P080 را طبق قاعده pieces تیک بزن؛ کل مرحله۸ همچنان ناقص است.
7. سپس **P081 — OBS + پیوند واحد مسئول به گره WBS، FR-STR-02**: اول جزئیات مرحله۸ plan را بخوان، سپس impact را بازیابی کن و پیاده‌سازی را شروع کن. RACI موضوع P082 و code engine/تاریخچه/نسخه‌بندی موضوع تکه‌های بعدی است؛ خارج از محدوده اختراع نکن.

## نکات محیط و رفع موانع شناخته‌شده

- Docker: `C:\Users\Rivas\AppData\Local\Programs\DockerDesktop\resources\bin\docker.exe`؛ engine29.9.3 در WSL. Windows میزبان 8GB و Docker حدود3.7GB RAM دارد؛ dev stack موجود را برای راحتی تست متوقف نکن و تنظیم VM را تغییر نده.
- `dotnet build-server shutdown --msbuild --vbcscompiler` idle build serverها را قبلاً آزاد کرد؛ روی اجرای فعال استفاده نکن. برای جلوگیری از فشار مجدد: MSBUILDDISABLENODEREUSE=1، DOTNET_CLI_USE_MSBUILD_SERVER=0 و build با `-m:1 -nr:false -p:UseSharedCompilation=false`.
- تست‌های Docker/Windows EventLog و restore شبکه ممکن است اجرای elevated ابزار را لازم داشته باشند. دو تلاش طولانی قبلی پیش از شروع process در automatic approval timeout شدند؛ دستورهای کوچک و مشخص بعدی اجرا شدند. آن timeoutها نتیجه شکست تست نیستند.
- Graphify MCP در دسترس نبود؛ CLI نصب‌شده با `uv trampoline failed to canonicalize script path` شکست خورد. گراف/گزارش موجود و منبع واقعی بررسی شد؛ recall/remember موفق یا نتیجه جدید Graphify ادعا نشود.
- skillها و specialistهای .NET نام‌برده AGENTS در نصب بررسی‌شده موجود نبودند؛ slopwatch/crap-analysis اجرا نشده‌اند. اگر بعداً نصب شدند، مطابق AGENTS استفاده کن؛ نام جعلی نساز.
- کار عامل‌های کمکی قبلی پایان یافته است؛ writer فعالی لازم نیست منتظرش بمانی. همه فایل‌های نهایی آن‌ها در همین working tree ادغام شده‌اند.

## محدودیت‌های عملیاتی باقی‌مانده

- صدور گواهی امنیتی پیش از بهره‌برداری و مرجع آن هنوز تصمیم/اجرای انسانی است؛ توسعه P081 معادل production-ready نیست.
- Admin integration و مجوزهای حداقلی باید صریح تنظیم شوند؛ حالت disabled موفقیت جعلی ندارد. نگهداری رویداد منبع Keycloak باید از قطعی polling بیشتر باشد؛ رویداد حذف‌شده قابل بازیابی ادعایی نیست.
- outbox بعد از سقف تلاش به بررسی/replay اپراتور نیاز دارد؛ durable inbox عمومی deferred است؛ consumer پایان قرارداد idempotent است. binding تولیدی باید قبل publish باشد؛ پیام unroutable pending می‌ماند.
- Linux CI این نوبت اجرا نشده است؛ رفع path تست Migrator به معنی تأیید اجرای Linux نیست.
- فایل حذف‌شده عمدی: `NoOpKeycloakSessionRevoker.cs`؛ جایگزین fail-explicit آن `UnavailableKeycloakSessionRevoker.cs` است. فایل‌ها و migrationهای دیگر را برای تمیز کردن checkpoint پاک نکن.

این فایل state فنی را قبل از commit ثبت می‌کند. برای ادامه، ابتدا موارد تست باقی‌مانده بالا را تعیین تکلیف کن؛ از ابتدا ممیزی و پیاده‌سازی را تکرار نکن.
