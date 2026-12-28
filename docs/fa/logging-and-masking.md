**زبان / Language:** فارسی | [English](../logging-and-masking.md) · [بازگشت به README](../../README.fa.md)

# لاگ‌گیری، ساخت cURL و ماسک کردن

این راهنما توضیح می‌دهد RestApiCommunication چگونه درخواست‌ها و پاسخ‌ها را ثبت می‌کند، چگونه logger خودتان را وصل می‌کنید، قالب ثبت‌شده چه شکلی دارد، مقادیر حساس چگونه ماسک می‌شوند و دستورهای cURL چگونه از روی ثبت‌ها ساخته می‌شوند.

## فهرست

- [نقطه اتصال لاگ‌گیری: `IHttpMessageInspector`](#نقطه-اتصال-لاگگیری-ihttpmessageinspector)
- [نوشتن ثبت‌ها در فایل](#نوشتن-ثبتها-در-فایل)
- [قالب ثبت](#قالب-ثبت)
- [واقعیت‌های ارسال](#واقعیتهای-ارسال)
- [ماسک کردن داده‌های حساس](#ماسک-کردن-دادههای-حساس)
- [ساخت cURL](#ساخت-curl)
- [`CacheLog`](#cachelog)
- [وضعیت گزارش‌شده به inspector](#وضعیت-گزارششده-به-inspector)
- [زمینه اجرا: `IExecutionContextAccessor`](#زمینه-اجرا-iexecutioncontextaccessor)
- [بهترین روش‌ها](#بهترین-روشها)

## نقطه اتصال لاگ‌گیری: `IHttpMessageInspector`

`RestApiClient` خودش فایلی نمی‌نویسد. ثبت‌های قالب‌بندی‌شده درخواست و پاسخ را به `IHttpMessageInspector`ی می‌دهد که به سازنده آن پاس داده شده است:

```text
public interface IHttpMessageInspector
{
    object BeforeSendRequest(string request);
    object BeforeSendRequest(string url, string request, string hostIp = null);
    Task<object> BeforeSendRequestAsync(string url, string request, string hostIp = null, CancellationToken cancellationToken = default);
    Task<object> BeforeSendRequestAsync(string request, CancellationToken cancellationToken = default);

    void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode);
    void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode, object correlationState);
    Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, CancellationToken cancellationToken = default);
    Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, object correlationState, CancellationToken cancellationToken = default);

    RestApiLowLevelTransmitDelegate CustomTransmitDelegate { get; set; }
    RestApiLowLevelTransmitDelegateAsync CustomTransmitDelegateAsync { get; set; }
}
```

- `BeforeSendRequest(request)` ثبت درخواست را دریافت می‌کند. شیئی که برمی‌گرداند به‌عنوان `correlationState` به `AfterReceiveReply(reply, status, correlationState)` پس داده می‌شود، تا یک logger بتواند این دو را جفت کند.
- `RestApiMessageInspector` یک کلاس پایه abstract با پیاده‌سازی‌های خالی است؛ `RestApiDummyMessageInspector` همه‌چیز را دور می‌ریزد (پیش‌فرض wrapper).
- `CustomTransmitDelegate` / `CustomTransmitDelegateAsync` فراخوانی شبکه را جایگزین می‌کنند. برای تست‌ها و transportهای سفارشی در نظر گرفته شده‌اند. مسیر همگام از `CustomTransmitDelegate` و مسیر ناهمگام از `CustomTransmitDelegateAsync` استفاده می‌کند.
- لایه انتقال overloadی را صدا می‌زند که فقط متن ثبت (و وضعیت همبستگی) را می‌گیرد.

wrapper با override کردن `MessageInspector` ‏inspector خود را وصل می‌کند:

```csharp
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using RestApiCommunication.MessageInspector;

public sealed class ConsoleInspector : RestApiMessageInspector
{
    public override object BeforeSendRequest(string request)
    {
        Console.WriteLine(request);
        return null;
    }

    public override void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode, object correlationState)
        => Console.WriteLine(reply);

    public override Task<object> BeforeSendRequestAsync(string request, CancellationToken cancellationToken = default)
    {
        Console.WriteLine(request);
        return Task.FromResult<object>(null);
    }

    public override Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, object correlationState, CancellationToken cancellationToken = default)
    {
        Console.WriteLine(reply);
        return Task.CompletedTask;
    }
}

public sealed class LoggedClient : RestApiClientAbstractWrapper
{
    public LoggedClient() => MessageInspector = new ConsoleInspector();
}
```

## نوشتن ثبت‌ها در فایل

ثبت‌ها شامل placeholderهای `%%Action%%` و `%%DateTime%%` هستند. انتظار می‌رود inspector آن‌ها را با نام action و زمانی که ورودی را می‌نویسد جایگزین کند. یک inspector مبتنی بر فایل می‌تواند درخواست و پاسخ را از طریق وضعیت همبستگی جفت کند:

```csharp
using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using RestApiCommunication.MessageInspector;

public sealed class FileInspector(string directory, string action) : RestApiMessageInspector
{
    private string Fill(string text) => text
        .Replace("%%Action%%", action)
        .Replace("%%DateTime%%", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));

    public override object BeforeSendRequest(string request)
    {
        var path = Path.Combine(directory, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.log");
        File.AppendAllText(path, Fill(request));
        return path;   // correlation state: the file this transaction belongs to
    }

    public override void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode, object correlationState)
    {
        if (correlationState is string path)
            File.AppendAllText(path, Fill(reply));
    }

    public override Task<object> BeforeSendRequestAsync(string request, CancellationToken cancellationToken = default)
        => Task.FromResult(BeforeSendRequest(request));

    public override Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, object correlationState, CancellationToken cancellationToken = default)
    {
        AfterReceiveReply(reply, httpStatusCode, correlationState);
        return Task.CompletedTask;
    }
}
```

هر تلاش مجدد، ‏redirect یا تازه‌سازی توکن یک ارسال جدید است، پس ثبت درخواست و پاسخ خودش را تولید می‌کند.

## قالب ثبت

یک ثبت درخواست به این شکل است (placeholderهای `%%Action%%` و `%%DateTime%%` قرار است توسط inspector با نام action و زمان نوشتن جایگزین شوند):

```text
============================================================================================ Action: [%%Action%%] ======================

##################### Request #####################

Request Time:
================
%%DateTime%%

Url:
================
[POST]  https://api.example.com/v1/orders

MachineName:
================
WEB01

Headers:
================
Accept        application/json
Authorization ***

Body:
================
⸨
{"sku":"ABC-1","quantity":2,"password":"***"}
⸩

Transmit:
================
timeout=30
```

ثبت پاسخ:

```text
##################### Response #####################

Reply Time:
================
%%DateTime%%

Headers:
================
HTTP/1.1 201 Created
Content-Type  application/json

Body:
================
⟦
{"id":"42","status":"created"}
⟧

🔚
```

- بدنه‌های درخواست با `⸨` / `⸩` و بدنه‌های پاسخ با `⟦` / `⟧` محدود می‌شوند و یک تراکنش با `🔚` پایان می‌یابد.
- بخش `Transmit:` فقط وقتی نوشته می‌شود که یکی از واقعیت‌های ارسال با مقدار پیش‌فرضش فرق داشته باشد (‏timeout حداقل یک ثانیه، نسخه صریح TLS، دور زدن اعتبارسنجی گواهی، احراز هویت proxy، ‏GraphQL).
- `LogResponseBodyOnlyOnFailure = true` بدنه پاسخ‌های موفق را با `<response body omitted on success (LogResponseBodyOnlyOnFailure)>` جایگزین می‌کند. می‌توان آن را روی wrapper یا برای هر فراخوانی تنظیم کرد.
- `CompletionOption = ResponseHeadersRead` بدنه را نخوانده باقی می‌گذارد و `<response body not read (CompletionOption = ResponseHeadersRead)>` را لاگ می‌کند.
- وقتی درخواست از طریق یک relay proxy می‌رود، ‏URL لاگ‌شده همان مقصد اصلی است که با `~ ` پیشوند گرفته است.
- وقتی یک فراخوانی استثنا پرتاب کند، ‏inspector ثبتی دریافت می‌کند که با `Exception ::` شروع می‌شود و پس از آن استثنا و استثنای داخلی آن می‌آید.
- اگر `UnescapeCharactersInLog` برابر `true` باشد (پیش‌فرض)، دنباله‌های escape در بدنه پاسخ لاگ‌شده unescape می‌شوند.

## واقعیت‌های ارسال

خط `Transmit:` واقعیت‌هایی را ثبت می‌کند که بازتولید cURL به آن‌ها نیاز دارد اما در URL، هدرها یا بدنه دیده نمی‌شوند. ‏`CurlTransmitFacts` (فضای نام `RestApiCommunication.Utilities`) آن را parse و قالب‌بندی می‌کند:

| کلید | معنا | اثر در cURL |
| --- | --- | --- |
| `timeout=<seconds>` | ‏timeout درخواست | `--max-time <seconds>` |
| `tls=1.2` / `tls=1.3` | نسخه صریح TLS | `--tlsv1.2` / `--tlsv1.3` |
| `insecure=1` | اعتبارسنجی گواهی دور زده شده | `-k` |
| `proxy=1` | احراز هویت proxy موجود است | `--proxy "***"` |
| `ser=GraphQL` | درخواست GraphQL | فشرده‌سازی فاصله‌های بدنه |

مثال: `timeout=30; tls=1.2; insecure=1`.

## ماسک کردن داده‌های حساس

ماسک کردن مقادیر حساس را با `***` ‏(`SensitiveBodyMasker.MaskToken`) جایگزین می‌کند.

| جزء | چه چیزی را ماسک می‌کند |
| --- | --- |
| `SensitiveHttpKeyMasker` | **نام‌های** هدر، کوکی، فرم و query string (تطبیق زیررشته‌ای بدون حساسیت به حروف بزرگ/کوچک): `password`، ‏`passwd`، ‏`pwd`، ‏`pass`، ‏`token`، ‏`secret`، ‏`apikey`، ‏`api-key`، ‏`api_key`، ‏`subscription-key` (و املاهای آن)، ‏`creditcard`، ‏`cardnumber`، ‏`cvv`، ‏`authorization`، ‏`cookie` |
| `SensitiveBodyMasker` | **مقادیر** حساس داخل بدنه‌های JSON، ‏XML/SOAP، ‏form-urlencoded و query string، با تطبیق نام کامل و نرمال‌شده فیلدهایی مانند `password`، ‏`token`، ‏`secret`، ‏`authorization`، ‏`cvv`، ‏`session`، ‏`cookie`، ‏`passport`، ‏`apiKey`، ‏`cardNumber`، ‏`creditCard` |
| `RestApiLogMasking.MaskIfEnabled(body, skip)` | نقطه ورودی مورد استفاده نویسنده‌های لاگ؛ کلیدهای زیر را اعمال می‌کند |

کلیدها:

| کلید | پیش‌فرض | اثر |
| --- | --- | --- |
| `RestApiLogMaskingOptions.MaskBodies` | `true` | کلید سراسری فرایند برای ماسک کردن بدنه |
| `RestApiClientOptions.SkipBodyMasking` (در wrapper: ‏`SkipBodyMasking`) | `false` | انصراف هر کلاینت از ماسک کردن بدنه |

```csharp
using RestApiCommunication.Extensions;
using RestApiCommunication.Model;

// Emergency switch: turn body masking off for the whole process.
RestApiLogMaskingOptions.MaskBodies = false;

// Mask a payload yourself before writing it somewhere else:
string safe = RestApiLogMasking.MaskIfEnabled(payload);

// Mask only if the caller did not opt out:
string safeUnlessSkipped = RestApiLogMasking.MaskIfEnabled(payload, skip: false);
```

- ‏URL هم ماسک می‌شود، پس اعتبارنامه‌هایی که در query string پاس داده می‌شوند به لاگ نمی‌رسند.
- ماسک کردن هدر مستقل از کلیدهای بدنه است.
- پاسخ هم ماسک می‌شود: ممکن است درخواست حامل گذرواژه باشد، اما این پاسخ است که یک توکن نشست قابل استفاده مجدد را برمی‌گرداند.
- اگر masker روی یک payload شکست بخورد، بدنه به‌جای نوشته شدن بدون ماسک، با `<body omitted: sensitive-value masking failed>` ‏(`RestApiLogMasking.MaskFailedPlaceholder`) جایگزین می‌شود و خود فراخوانی شکست نمی‌خورد.
- قطعه پیام داخل `RestApiTransmitFailedException` هم ماسک می‌شود.
- ماسک کردن هنگام نوشتن ثبت انجام می‌شود. هر چیزی که بعداً ثبت را نمایش دهد (از جمله ساخت cURL) همان چیزی را نشان می‌دهد که فایل نگه داشته است.

## ساخت cURL

دستور cURL در فایل لاگ **ذخیره نمی‌شود**. نمایشگر HTML لاگ (`LogHtmlRenderer`) آن را هنگام رندر، از متد، ‏URL، هدرها و بدنه درخواست در ثبت به‌علاوه خط واقعیت‌های `Transmit:` ‏(`CurlTransmitFacts`) دوباره می‌سازد. این کار ثبت‌ها را کوچک نگه می‌دارد. ‏`Curl.Build` عمومی است:

```csharp
using RestApiCommunication.Utilities;

string command = Curl.Build(
    method: "POST",
    url: "https://api.example.com/v1/orders",
    headers: [("Content-Type", "application/json"), ("Authorization", "***")],
    body: "{\"sku\":\"ABC-1\"}",
    facts: default);

// With transmit facts parsed from the log:
if (CurlTransmitFacts.TryParse("timeout=30; tls=1.2", out var facts))
{
    string withFacts = Curl.Build("GET", "https://api.example.com/v1/orders/42", [], null, facts);
}
```

- `User-Agent` به `-A` تبدیل می‌شود؛ هدرهای دیگر به `-H`.
- بدنه با `-d` پاس داده می‌شود، یا برای `multipart/form-data` با `-F`.
- مقادیر برای shell escape می‌شوند، پس یک دستور کپی‌شده نمی‌تواند دستورهای اضافی shell را تزریق کند.
- اگر ساخت شکست بخورد، نتیجه `<Unable to generate cURL: ...>` است.

چون دستور از متن لاگ‌شده ساخته می‌شود، همان مقادیر ماسک‌شده ثبت را در بر دارد.

## `CacheLog`

`CacheLog` برای جستجوهایی که از cache پاسخ داده شده‌اند ثبت‌هایی با همان قالب می‌سازد، تا نمایشگر HTML آن‌ها را مانند فراخوانی‌های واقعی نمایش دهد:

```csharp
using RestApiCommunication.Extensions;

string requestPart = CacheLog.Request(cache: "Redis:0", key: "orders:42");
string replyPart = CacheLog.Reply(payload: "{\"id\":\"42\"}");
```

`requestPart` را به `BeforeSendRequest(request)` و `replyPart` را به `AfterReceiveReply(reply, status)` بدهید. یک ثبت cache بخش `Url:` یا `Headers:` ندارد؛ در عوض بخش درخواست یک بخش `Cache:` دارد که نام cache را می‌گوید. کلید به‌عنوان بدنه درخواست و payload به‌عنوان بدنه پاسخ نوشته می‌شود.

## وضعیت گزارش‌شده به inspector

`AfterReceiveReply` وضعیت HTTP را همراه با ثبت دریافت می‌کند:

- برای یک پاسخ، وضعیت همان وضعیتی است که سرور فرستاده، مگر اینکه `ReportedStatusResolver` آن را بر اساس بدنه به وضعیت دیگری نگاشت کند.
- برای شکستی پیش از هر پاسخی، ‏timeoutها `408 Request Timeout` و خطاهای اتصال (رد شدن، ‏DNS، ‏TLS، پاسخ ناقص) ‏`502 Bad Gateway` را گزارش می‌کنند. شکست‌های دیگر `null` گزارش می‌کنند.

## زمینه اجرا: `IExecutionContextAccessor`

`IExecutionContextAccessor` و `IExecutionContext` (فضای نام `RestApiCommunication.Interfaces`) به یک کلاینت اجازه می‌دهند هر ارسال را داخل یک scope محیطی، مانند scope همبستگی یا یک unit of work، اجرا کند. ‏`RestApiClientAbstractWrapper<TContext>` این accessor را پیاده‌سازی می‌کند و `ExecutionContext` را در اختیار می‌گذارد.
[معماری](architecture.md#execution-context-restapiclientabstractwrappertcontext) را ببینید.

## بهترین روش‌ها

- ماسک کردن بدنه را در محیط production روشن نگه دارید؛ از `SkipBodyMasking` فقط برای سرویس‌هایی استفاده کنید که payloadهایشان مطمئناً هیچ رازی ندارند و فقط در محیط‌های کنترل‌شده.
- `%%Action%%` و `%%DateTime%%` را در inspector جایگزین کنید؛ در غیر این صورت placeholderها در نمایشگر ظاهر می‌شوند.
- inspectorها را سریع و مقاوم در برابر استثنا بنویسید؛ آن‌ها هم‌زمان با هر فراخوانی اجرا می‌شوند.
- ثبت‌ها را جایی ذخیره کنید که نمایشگر HTML لاگ بتواند آن‌ها را به‌صورت `text/plain` ارائه دهد.

همچنین ببینید: [نمایشگر HTML لاگ](html-log-viewer.md) · [معماری](architecture.md) ·
[سیاست‌ها و مدیریت خطا](policies-and-error-handling.md)
