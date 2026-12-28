**زبان / Language:** فارسی | [English](../html-log-viewer.md) · [بازگشت به README](../../README.fa.md)

# نمایشگر HTML لاگ

فضای نام `RestApiCommunication.LogViewer` ثبت‌های متنی ساده‌ای را که در [logging-and-masking.md](logging-and-masking.md) توضیح داده شده‌اند به یک صفحه HTML خودکفا تبدیل می‌کند: بخش‌های رنگی، تراکنش‌های جمع‌شونده، بدنه‌های JSON/XML به‌صورت درخت‌های بازشونده، یک دستور cURL ساخته‌شده برای هر درخواست، و کنترل‌های تم، فونت و شکستن خط.

## فهرست

- [نمایشگر چه چیزی نشان می‌دهد](#نمایشگر-چه-چیزی-نشان-میدهد)
- [یکپارچه‌سازی با ASP.NET Core](#یکپارچهسازی-با-aspnet-core)
  - [‏middleware چگونه تصمیم می‌گیرد](#middleware-چگونه-تصمیم-میگیرد)
  - [جایگاه در pipeline](#جایگاه-در-pipeline)
  - [`LogHtmlOptions`](#loghtmloptions)
- [دریافت متن خام](#دریافت-متن-خام)
- [رندر مستقیم](#رندر-مستقیم)
- [رندر بدنه](#رندر-بدنه)
- [پنل cURL](#پنل-curl)
- [نوار ابزار](#نوار-ابزار)
- [تنظیمات مرورگر](#تنظیمات-مرورگر)
- [عیب‌یابی](#عیبیابی)
- [بهترین روش‌ها](#بهترین-روشها)

## نمایشگر چه چیزی نشان می‌دهد

- سربرگ فایل ثبت و action هر تراکنش.
- هر تراکنش به‌صورت یک بلوک جمع‌شونده (`<details>`/`<summary>`، ‏HTML بومی)، همراه با بخش‌های درخواست و پاسخ، زمان‌ها و مدت زمانی که هر دو زمان قابل parse باشند.
- ‏URL، نام ماشین، هدرها و بدنه‌ها، رنگی‌شده بر اساس بخش.
- بدنه‌های JSON و XML به‌صورت درخت‌های تورفته و قابل جمع شدن برای هر گره.
- یک دستور cURL ساخته‌شده از هر درخواست، آماده کپی.
- بلوک‌های پاسخ قدیمی (`#### Replay Time:` / `#### Replay:`) هم به‌عنوان پاسخ شناخته می‌شوند.

خطوط ناشناخته escape شده و عیناً خروجی داده می‌شوند، پس ثبتی که بخش‌های اضافی دارد همچنان رندر می‌شود.

## یکپارچه‌سازی با ASP.NET Core

```csharp
using RestApiCommunication.LogViewer;

var builder = WebApplication.CreateBuilder();
var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.UseLogHtml(options =>
{
    options.PathPrefixes = ["/logs"];          // only inspect these paths (default: every path)
    options.MaxContentBytes = 4 * 1024 * 1024; // default: 8 MB
    options.BypassQueryKey = "raw";            // default
});

app.MapGet("/logs/{name}", (string name) =>
    Results.Text(File.ReadAllText(Path.Combine("logs", name)), "text/plain"));

app.Run();
```

`UseLogHtml()` بدون آرگومان از `LogHtmlOptions` پیش‌فرض استفاده می‌کند.

تشخیص بر اساس **محتوا** است، نه route: هر پاسخ `text/plain` با وضعیت `200` که بدنه‌اش شبیه یک ثبت باشد بازنویسی می‌شود. بنابراین endpointهای موجودی که فایل‌های لاگ را ارائه می‌دهند بدون هیچ تغییری در خود endpointها نمایشگر را دریافت می‌کنند.

### ‏middleware چگونه تصمیم می‌گیرد

```text
incoming request
   │ GET or HEAD? ── no ─────────────────────────────► pass through
   │ bypass query key present (and not 0/false)? ─ yes ► pass through
   │ path matches PathPrefixes (if configured)? ─ no ─► pass through
   ▼
buffer the downstream response
   │ status 200?  content type text/plain?  no Content-Disposition?  no Content-Encoding?
   │ 0 < length <= MaxContentBytes?  LogHtmlRenderer.IsLogCapture(body)?  renderer succeeded?
   ├─ all yes ─► write HTML (text/html; charset=utf-8)
   └─ otherwise ► write the original bytes unchanged
```

`LogHtmlMiddleware` پاسخ درخواست‌های GET/HEAD را بافر می‌کند و فقط وقتی همه این شرایط برقرار باشد آن را بازنویسی می‌کند:

- وضعیت پاسخ `200` باشد؛
- نوع محتوا با `text/plain` شروع شود؛
- پاسخ پیوست نباشد (`Content-Disposition`) و کدگذاری نشده باشد (`Content-Encoding`)؛
- بدنه خالی نباشد و از `MaxContentBytes` بزرگ‌تر نباشد؛
- `LogHtmlRenderer.IsLogCapture` بدنه را به‌عنوان یک ثبت بشناسد؛
- درخواست کلید query دور زدن را نداشته باشد (`?raw` یا `?raw=1`؛ ‏`?raw=0` و `?raw=false` دور نمی‌زنند).

در هر حالت دیگر — از جمله استثنای renderer — بایت‌های اصلی بدون تغییر برگردانده می‌شوند. ‏middleware در صورت خطا عبور می‌دهد (fail open): نمایش لاگی که خراب شود بدتر از نمایش لاگی است که متن ساده باشد.

اگر pipeline پایین‌دستی استثنا پرتاب کند، بافر دور ریخته می‌شود و استثنا منتشر می‌شود، پس یک exception handler بالادستی همچنان می‌تواند یک صفحه خطای تمیز بنویسد.

‏BOM ابتدایی UTF-8 هنگام تشخیص بدنه نادیده گرفته می‌شود.

### جایگاه در pipeline

middleware را پایین‌دست authentication و authorization و بالادست endpointهایی قرار دهید که لاگ‌ها را ارائه می‌دهند. به این ترتیب کاربران غیرمجاز هرگز لاگ‌های رندرشده را دریافت نمی‌کنند و middleware پاسخ endpoint را پیش از نوشته شدن برای کلاینت می‌بیند.

اگر فشرده‌سازی پاسخ بالاتر از middleware فعال باشد، ‏HTML رندرشده در مسیر خروج فشرده می‌شود؛ middleware مقدار `Content-Length` را پاک می‌کند تا طول هرگز اشتباه نباشد.

### `LogHtmlOptions`

| پراپرتی | پیش‌فرض | توضیح |
| --- | --- | --- |
| `MaxContentBytes` | `8 * 1024 * 1024` | پاسخ‌های بزرگ‌تر دست‌نخورده عبور می‌کنند. سند رندرشده چند برابر منبع خود حجم دارد، پس این سقف از مرورگر محافظت می‌کند |
| `PathPrefixes` | `null` (همه مسیرها) | middleware را به این پیشوندهای مسیر محدود می‌کند (آگاه از segment، بدون حساسیت به حروف بزرگ/کوچک). آن را روی میزبانی تنظیم کنید که `text/plain` نامرتبط زیادی ارائه می‌دهد |
| `BypassQueryKey` | `"raw"` | کلید query که بایت‌های اصلی را برمی‌گرداند. مقدار خالی دور زدن را غیرفعال می‌کند |

## دریافت متن خام

کلید دور زدن را به هر URL نمایشگر اضافه کنید:

```text
/logs/orders.log          → HTML viewer
/logs/orders.log?raw      → original plain text
/logs/orders.log?raw=1    → original plain text
/logs/orders.log?raw=0    → HTML viewer
```

endpointهای دانلودی که `Content-Disposition` را تنظیم می‌کنند هرگز بازنویسی نمی‌شوند، پس دانلود فایل همچنان فایل `.txt` را تحویل می‌دهد.

## رندر مستقیم

```csharp
using RestApiCommunication.LogViewer;

string logText = await File.ReadAllTextAsync("logs/orders.log");

if (LogHtmlRenderer.IsLogCapture(logText))
{
    string html = LogHtmlRenderer.Render(logText, title: "Orders log");
    await File.WriteAllTextAsync("logs/orders.html", html);
}
```

- `IsLogCapture(string text)` یک پیشوند ثابت از متن را برای بنرهای درخواست/پاسخ یا سربرگ فایل بررسی می‌کند.
- `Render(string logText, string title = null)` سند کامل HTML، شامل CSS و JavaScript، را برمی‌گرداند؛ هرگز `null` برنمی‌گرداند. وقتی `title` حذف شود، عنوان از سربرگ فایل ثبت گرفته می‌شود.

یک endpoint حداقلی که بدون middleware در لحظه رندر می‌کند:

```csharp
var builder = WebApplication.CreateBuilder();
var app = builder.Build();

app.MapGet("/viewer/{name}", (string name) =>
{
    var text = File.ReadAllText(Path.Combine("logs", name));
    return LogHtmlRenderer.IsLogCapture(text)
        ? Results.Content(LogHtmlRenderer.Render(text, name), "text/html; charset=utf-8")
        : Results.Text(text, "text/plain");
});
```

چون سند خودکفا است، یک فایل `.html` ذخیره‌شده از روی دیسک (`file://`) باز می‌شود و استایل‌ها، اسکریپت‌ها و عملیات متن خام آن کار می‌کنند.

## رندر بدنه

- بدنه‌های JSON و XML به‌صورت درخت رندر می‌شوند: با فاصله‌های واقعی تورفته، و هر container در یک عنصر `<details>` تا قابل جمع شدن باشد. گره‌های عمق ۴ و عمیق‌تر در ابتدا جمع‌شده هستند.
- renderer درخت سخت‌گیر است: اگر بدنه ساختار تمیزی نداشته باشد (ثبت ناقص، آکولادهای نامتوازن، تگ‌های ناهمخوان)، به colorizer تخت برمی‌گردد که آنچه را می‌تواند رنگ می‌کند و هرگز ورودی را رد نمی‌کند.
- بدنه‌های بزرگ‌تر از ۴٬۰۰۰٬۰۰۰ کاراکتر به درخت تبدیل نمی‌شوند و بدنه‌های فراتر از حد colorizer به‌صورت متن ساده نمایش داده می‌شوند.
- خطوط تزئینی `====` به خطوط مویی تبدیل می‌شوند و کاراکترهای جداکننده بدنه به حاشیه پنل تبدیل می‌شوند. ‏`?raw` همچنان منبع حقیقتِ وفادار به بایت باقی می‌ماند.

## پنل cURL

دستور cURL در زمان رندر از متد، ‏URL، هدرها و بدنه درخواست در ثبت، به‌علاوه خط واقعیت‌های `Transmit:` ساخته می‌شود. ثبت‌هایی که نویسنده‌های قدیمی‌تر نوشته‌اند و یک بلوک cURL را در خود جا داده‌اند، به‌جای آن از همان بلوک جاسازی‌شده نمایش داده می‌شوند. چون دستور از متن لاگ‌شده ساخته می‌شود، مقادیر ماسک‌شده ماسک‌شده باقی می‌مانند. [logging-and-masking.md](logging-and-masking.md#ساخت-curl) را ببینید.

ثبت‌های cache تولیدشده توسط `CacheLog` ‏URL یا هدر ندارند، پس برای آن‌ها cURL ساخته نمی‌شود.

## نوار ابزار

نوار ابزار صفحه این موارد را ارائه می‌دهد:

| کنترل | کاربرد |
| --- | --- |
| انتخابگر تم | انتخاب یکی از تم‌های رنگی داخلی (گونه‌های تیره و روشن مانند VS Code، ‏One Dark Pro، ‏Catppuccin Latte و دیگران) |
| انتخابگر فونت | انتخاب فونت monospace |
| `wrap: on` | تغییر وضعیت شکستن خط |
| `expand all` | باز یا جمع کردن همه تراکنش‌ها |
| `open as raw` | باز کردن متن اصلی لاگ |
| `copy as raw` | کپی کردن متن اصلی لاگ |
| `save as raw` | ذخیره متن اصلی لاگ |

هر بخش همچنین دکمه‌های جمع کردن، کپی و ذخیره دارد که با hover آشکار می‌شوند. لاگ اصلی داخل صفحه حمل می‌شود، پس عملیات خام به‌صورت آفلاین کار می‌کنند.

## تنظیمات مرورگر

صفحه تم، فونت و حالت شکستن خط انتخاب‌شده را در `localStorage` زیر کلیدهای `restapi-log-theme`، ‏`restapi-log-font` و `restapi-log-wrap` ذخیره می‌کند. تنظیمات پیش از اولین paint بازیابی می‌شوند تا چشمک تم پیش‌فرض دیده نشود. اگر `localStorage` در دسترس نباشد (مثلاً در بعضی originهای `file://`)، صفحه همچنان با مقادیر پیش‌فرض کار می‌کند.

## عیب‌یابی

| نشانه | علت محتمل | رفع |
| --- | --- | --- |
| لاگ به‌صورت متن ساده نمایش داده می‌شود | نوع محتوا `text/plain` نیست، وضعیت 200 نیست، یا بدنه به‌عنوان ثبت شناخته نمی‌شود | ثبت را به‌صورت `text/plain` با وضعیت 200 ارائه دهید؛ بررسی کنید که بنرهای درخواست/پاسخ را داشته باشد |
| لاگ به‌جای رندر شدن دانلود می‌شود | `Content-Disposition` تنظیم شده است | آن را برای نمایش درون‌خطی حذف کنید، یا از عملیات خام نمایشگر استفاده کنید |
| برای لاگ‌های بزرگ چیزی تغییر نمی‌کند | بدنه از `MaxContentBytes` بیشتر است | `MaxContentBytes` را افزایش دهید |
| صفحات متنی نامرتبط بررسی می‌شوند | `PathPrefixes` تنظیم نشده است | `PathPrefixes` را روی مسیرهای لاگ تنظیم کنید |
| `%%Action%%` یا `%%DateTime%%` دیده می‌شود | ‏inspector ‏placeholderها را جایگزین نکرده است | هنگام نوشتن ثبت آن‌ها را جایگزین کنید |
| بدنه‌ها به‌جای درخت تخت نمایش داده می‌شوند | بدنه ناقص یا خیلی بزرگ است | بازگشت مورد انتظار است؛ برای بررسی از `?raw` استفاده کنید |

## بهترین روش‌ها

- endpointهای لاگ را با authentication و authorization محافظت کنید؛ ثبت‌ها حتی پس از ماسک شدن می‌توانند داده‌های کسب‌وکاری داشته باشند.
- روی میزبان‌هایی که محتوای متن ساده دیگری ارائه می‌دهند `PathPrefixes` را تنظیم کنید.
- `MaxContentBytes` را برای مرورگر کاربران خود در حد معقول نگه دارید.
- متن خام را برای ممیزی و diff با `?raw` در دسترس نگه دارید.

همچنین ببینید: [لاگ‌گیری و ماسک کردن](logging-and-masking.md) · [معماری](architecture.md)
