**زبان / Language:** فارسی | [English](README.md)

<div dir="rtl">

# RestApiCommunication

**RestApiCommunication** یک کتابخانه کلاینت HTTP برای ‎.NET 10 است که برای فراخوانی APIهای REST، JSON، XML، SOAP، GraphQL، فرم urlencoded و query string ساخته شده است. این کتابخانه `HttpClient` را با امکانات زیر در بر می‌گیرد:

- **متدهای کمکی ارسالِ نوع‌دار (typed)** که شیء درخواست را سریالایز می‌کنند، آن را می‌فرستند و پاسخ را در یک فراخوانی دیسریالایز می‌کنند؛
- **سریالایزیشن قابل‌تعویض** (Newtonsoft.Json برای JSON، ‏`XmlSerializer` برای XML/SOAP، به‌علاوه قالب‌های GraphQL، ‏query string، ‏form-urlencoded و سفارشی)؛
- **کمک‌کننده‌های احراز هویت** (Basic، ‏Bearer، توکن با طرح سفارشی، نام کاربری/گذرواژه، اعتبارنامه شبکه، توکن Bearer ناهمگام)؛
- **سیاست‌های مدیریت پاسخ** برای تلاش مجدد (retry)، دنبال کردن redirect و تازه‌سازی توکن هنگام `401`؛
- **ثبت لاگ درخواست/پاسخ** از طریق یک اینترفیس کوچک inspector، همراه با **ماسک کردن مقادیر حساس**؛
- **بازسازی دستور cURL** درخواست‌های ثبت‌شده؛ و
- یک **نمایشگر تعاملی HTML لاگ** (`UseLogHtml`) برای ASP.NET Core.

این کتابخانه دو سطح API دارد. بیشتر برنامه‌ها یک کلاینت نوع‌دار از `RestApiClientAbstractWrapper` مشتق می‌کنند و متدهای کمکی ارسال را صدا می‌زنند. وقتی به کد وضعیت، هدرها یا بدنه خام نیاز دارید، می‌توانید مستقیماً از `RestApiClient` به همراه `RestApiRequest`/`RestApiResponse` استفاده کنید.

</div>

## فهرست

- [چرا RestApiCommunication؟](#چرا-restapicommunication)
- [جدول امکانات](#جدول-امکانات)
- [پیش‌نیازها](#پیشنیازها)
- [نصب](#نصب)
- [ساختار پروژه](#ساختار-پروژه)
- [مفاهیم اصلی](#مفاهیم-اصلی)
- [شروع سریع](#شروع-سریع)
  - [۱. پیکربندی قرارداد JSON](#۱-پیکربندی-قرارداد-json)
  - [۲. ساخت یک کلاینت نوع‌دار](#۲-ساخت-یک-کلاینت-نوع‌دار)
  - [۳. استفاده از کلاینت](#۳-استفاده-از-کلاینت)
  - [۴. query string، هدرها و گزینه‌های هر فراخوانی](#۴-query-string-هدرها-و-گزینههای-هر-فراخوانی)
  - [۵. احراز هویت، سیاست‌ها، timeout و خطاها](#۵-احراز-هویت-سیاستها-timeout-و-خطاها)
  - [API سطح پایین: `RestApiClient`، ‏`RestApiRequest`، ‏`RestApiResponse`](#api-سطح-پایین-restapiclient-restapirequest-restapiresponse)
- [مرجع متدهای کمکی ارسال](#مرجع-متدهای-کمکی-ارسال)
- [مرجع گزینه‌های ارسال](#مرجع-گزینههای-ارسال)
- [سریالایزیشن و نوع محتوا](#سریالایزیشن-و-نوع-محتوا)
- [مرجع احراز هویت](#مرجع-احراز-هویت)
- [مرجع سیاست‌های مدیریت پاسخ](#مرجع-سیاستهای-مدیریت-پاسخ)
- [مرجع سیاست‌های مدیریت استثنا](#مرجع-سیاستهای-مدیریت-استثنا)
- [انواع استثنا](#انواع-استثنا)
- [timeout و لغو (cancellation)](#timeout-و-لغو-cancellation)
- [هدرهای پراکسی رله](#هدرهای-پراکسی-رله)
- [لاگ‌گیری، ساخت cURL و ماسک کردن](#لاگ‌گیری-ساخت-curl-و-ماسک-کردن)
- [نمایشگر HTML لاگ](#نمایشگر-html-لاگ)
- [تست](#تست)
- [پکیج NuGet و انتشار نسخه‌ها](#پکیج-nuget-و-انتشار-نسخهها)
- [بیلد و تست محلی](#بیلد-و-تست-محلی)
- [راهنماهای تفصیلی](#راهنماهای-تفصیلی)
- [مجوز](#مجوز)

## چرا RestApiCommunication؟

`HttpClient` در جابه‌جایی بایت‌ها عالی است، اما هر یکپارچه‌سازی در نهایت همان دغدغه‌های جانبی را دوباره پیاده‌سازی می‌کند: انتخاب سریالایزر، افزودن احراز هویت، تصمیم‌گیری درباره معنای پاسخ غیر 2xx، تلاش مجدد برای خطاهای گذرا، تازه‌سازی توکن منقضی، دنبال کردن redirectها، ثبت لاگ تبادل بدون افشای اطلاعات محرمانه، و بازتولید یک فراخوانی ناموفق با cURL. ‏RestApiCommunication این دغدغه‌ها را پشت یک مدل یکپارچه جمع می‌کند:

| دغدغه | با `HttpClient` خام | با RestApiCommunication |
| --- | --- | --- |
| سریالایزیشن | فراخوانی دستی `JsonSerializer`/`XmlSerializer` برای هر endpoint | یک متد کمکی نوع‌دار برای هر قالب (`SendObjectAsJsonAsync`، ‏`SendObjectAsXmlAsync`، ...) |
| احراز هویت | ساخت دستی هدرها | اشیای احراز هویت روی کلاینت یا برای هر فراخوانی |
| انقضای توکن | مدیریت سفارشی 401 | سیاست پیش‌فرض 401 در صورت فعال‌سازی، توکن را تازه و دوباره تلاش می‌کند |
| redirect | ‏`AllowAutoRedirect` در سطح handler | کنترل در سطح سیاست: دنبال کردن، برگرداندن یا پرتاب استثنا |
| تلاش مجدد | حلقه‌های سفارشی | ‏`RestApiResponseHandlePolicyRetry` با شرط روی بدنه/وضعیت |
| بدنه خطا | ‏`EnsureSuccessStatusCode` استثنا پرتاب می‌کند | سیاست مدیریت استثنا انتخاب می‌کند: برگرداندن بدنه، برگرداندن `null` یا پرتاب استثنا |
| لاگ‌گیری | ‏`DelegatingHandler` سفارشی | ‏`IHttpMessageInspector` لاگ‌های ساخت‌یافته درخواست/پاسخ را دریافت می‌کند |
| اطلاعات محرمانه در لاگ | به‌راحتی فراموش می‌شود | هدرها، کوکی‌ها، query stringها و بدنه‌ها ماسک می‌شوند |
| بازتولید فراخوانی | دستی | نمایشگر HTML از روی لاگ یک دستور cURL می‌سازد |

## جدول امکانات

| حوزه | قابلیت‌ها |
| --- | --- |
| متدهای HTTP | ‏GET، ‏POST، ‏PUT، ‏PATCH، ‏DELETE، ‏HEAD، ‏OPTIONS، ‏TRACE، ‏COPY، ‏MERGE، ‏SEARCH (سطح پایین)؛ ‏GET، ‏POST، ‏PUT، ‏PATCH، ‏DELETE و DELETE همراه بدنه (wrapper) |
| قالب‌های درخواست | ‏JSON، ‏XML، ‏پوش SOAP 1.1/1.2، ‏GraphQL، ‏`application/x-www-form-urlencoded`، ‏query string، سفارشی (`ISerializable`)، ‏`HttpContent` خام (multipart) |
| قالب‌های پاسخ | ‏JSON، آرایه‌های JSON (گونه‌های stream/regex)، ‏XML، ‏پوش SOAP، ‏`data` در GraphQL، متن خام |
| احراز هویت | ‏Basic، ‏Bearer، توکن بدون پیشوند، توکن با طرح سفارشی، گونه‌های نام کاربری/گذرواژه، اعتبارنامه شبکه (NTLM/Negotiate)، توکن Bearer ناهمگام |
| سیاست‌ها | تلاش مجدد بر اساس شرط، دنبال کردن/برگرداندن/پرتاب استثنا برای redirect، تازه‌سازی توکن و تلاش مجدد برای 401، سیاست‌های سفارشی |
| تاب‌آوری | ‏timeout برای هر فراخوانی، لغو توسط فراخواننده، watchdog که لغو فراخواننده را از timeout تشخیص می‌دهد، سقف همزمانی |
| مشاهده‌پذیری | لاگ‌های متنی ساخت‌یافته، ‏`ReportedStatusResolver`، ‏`CacheLog`، ‏scopeهای زمان‌سنجی و ارسال |
| امنیت | ماسک کردن گذرواژه‌ها، توکن‌ها، کلیدهای API، کوکی‌ها و اطلاعات کارت در هدرها، URLها و بدنه‌ها |
| ابزارها | ساخت cURL، نمایشگر HTML لاگ با درخت JSON/XML، تم، فونت و کنترل شکست خط |
| میزبانی | هر برنامه ‎.NET 10؛ میان‌افزار نمایشگر لاگ برای ASP.NET Core است |

## پیش‌نیازها

- [SDK ‏‎.NET 10](https://dotnet.microsoft.com/)
- [Newtonsoft.Json](https://www.newtonsoft.com/json) نسخه 13.0.4 (ارجاع‌شده توسط کتابخانه)
- فریم‌ورک مشترک ASP.NET Core (ارجاع‌شده توسط کتابخانه برای میان‌افزار نمایشگر لاگ)

## نصب

پکیج را از [NuGet.org](https://www.nuget.org/packages/RestApiCommunication) نصب کنید:

```bash
dotnet add package RestApiCommunication
```

یا یک ارجاع پکیج به فایل پروژه خود اضافه کنید:

```xml
<ItemGroup>
  <PackageReference Include="RestApiCommunication" Version="1.0.3" />
</ItemGroup>
```

همچنین می‌توان کتابخانه را مستقیماً از سورس به‌صورت ارجاع پروژه استفاده کرد:

```xml
<ItemGroup>
  <ProjectReference Include="..\RestApiCommunication\src\RestApiCommunication\RestApiCommunication.csproj" />
</ItemGroup>
```

یا از خط فرمان، داخل پروژه برنامه خود:

```bash
dotnet add reference path/to/RestApiCommunication/src/RestApiCommunication/RestApiCommunication.csproj
```

## ساختار پروژه

```text
RestApiCommunication.slnx
├── src/RestApiCommunication/
│   ├── Client/            RestApiClient, RestApiClientAbstractWrapper, HttpClient pool, scopes
│   ├── Model/             RestApiRequest/Response, client & transmit options, authentication, policies
│   ├── Serializing/       JSON (Newtonsoft.Json), XML, SOAP envelope, GraphQL, query string, form
│   ├── Exceptions/        RestApiException hierarchy and exception-handle policies
│   ├── Extensions/        Transmit helpers, header helpers, log dumps, masking entry point, CacheLog
│   ├── MessageInspector/  IHttpMessageInspector implementations (logging seam)
│   ├── Internal/          Sensitive body/key maskers
│   ├── Utilities/         cURL builder and transmit facts
│   └── LogViewer/         LogHtmlRenderer, LogHtmlMiddleware, UseLogHtml
├── tests/RestApiCommunication.Tests/   xUnit v3 test suite
├── docs/                  English deep-dive guides
├── docs/fa/               Persian deep-dive guides
├── README.md              English documentation
└── README.fa.md           Persian documentation
```

## مفاهیم اصلی

| مفهوم | نوع | نقش |
| --- | --- | --- |
| پایه کلاینت نوع‌دار | `RestApiClientAbstractWrapper` | تنظیمات هر سرویس (URL پایه، هدرها، احراز هویت، سیاست‌ها، inspector) را نگه می‌دارد و متدهای ارسال protected را ارائه می‌کند |
| متدهای کمکی ارسال | `TransmitExtensions` | متدهای extension روی شیء درخواست که سریالایز می‌کنند، یک متد ارسال را صدا می‌زنند و دیسریالایز می‌کنند |
| گزینه‌های ارسال | `RestApiTransmitOptions`، ‏`RestApiTransmitAsyncOptions` | تنظیمات هر فراخوانی و متد ارسال (delegate) مورد استفاده |
| لایه انتقال | `RestApiClient` | ‏`HttpRequestMessage` را می‌سازد، آن را از طریق `HttpClient` موجود در pool می‌فرستد، لاگ می‌نویسد و سیاست‌های مدیریت پاسخ را اعمال می‌کند |
| درخواست / پاسخ | `RestApiRequest`، ‏`RestApiResponse` | مدل‌های پیام سطح پایین |
| نقطه اتصال لاگ | `IHttpMessageInspector` | لاگ‌های قالب‌بندی‌شده درخواست و پاسخ را دریافت می‌کند |
| قرارداد JSON | `RestApiJsonSettings` | تنظیمات Newtonsoft.Json در سطح فرایند که میزبان فراهم می‌کند |

جریان یک فراخوانی نوع‌دار به این شکل است:

```text
request.SendObjectAsJsonAsync<TIn, TOut>(url, options)
   │ serialize TIn (JSON)
   ▼
options.TransmitAsync  ──►  wrapper.PostDataAsync / GetDataAsync / PutDataAsync / ...
   │ build RestApiClientOptions + RestApiRequest
   ▼
RestApiClient.ExecuteAsync ── log request ── HttpClient ── log response ── response-handle policies
   │
   ▼
wrapper.HandleResponse (status check + ExceptionHandlePolicy) ──► raw response text
   │ deserialize TOut
   ▼
TOut
```

## شروع سریع

### ۱. پیکربندی قرارداد JSON

سریالایزیشن JSON از Newtonsoft.Json با تنظیماتی استفاده می‌کند که برنامه میزبان یک بار از طریق `RestApiJsonSettings.Use` فراهم می‌کند. محل معمول آن سازنده static کلاس کلاینت شماست که runtime تضمین می‌کند پیش از ساخته شدن اولین نمونه اجرا شود:

```csharp
using Newtonsoft.Json;
using RestApiCommunication.Serializing;

RestApiJsonSettings.Use(new JsonSerializerSettings
{
    NullValueHandling = NullValueHandling.Ignore
});
```

اگر هیچ‌وقت `RestApiJsonSettings.Use` فراخوانی نشود، اولین سریالایزیشن JSON به‌جای استفاده بی‌صدا از پیش‌فرض‌های Newtonsoft یک `InvalidOperationException` پرتاب می‌کند. این تنظیم در سطح فرایند است، پس همه‌جا آن را با همان شیء تنظیمات فراخوانی کنید.

### ۲. ساخت یک کلاینت نوع‌دار

متدهای ارسال `RestApiClientAbstractWrapper` ‏(`GetDataAsync`، ‏`PostDataAsync`، ...) به‌صورت `protected` هستند، بنابراین برنامه آن‌ها را از طریق کلاس کلاینت خودش در اختیار قرار می‌دهد. مثال زیر GET، ‏POST، ‏PUT، ‏PATCH و DELETE، یک query string و یک هدر مخصوص یک فراخوانی را پوشش می‌دهد:

```csharp
using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RestApiCommunication.Client;
using RestApiCommunication.Exceptions.ExceptionHandlePolicy;
using RestApiCommunication.Extensions;
using RestApiCommunication.Model;
using RestApiCommunication.Model.Authentication;
using RestApiCommunication.Model.ResponseHandlePolicies.Retry;
using RestApiCommunication.Model.TransmitOptions;

public sealed class OrdersClient : RestApiClientAbstractWrapper
{
    static OrdersClient() => RestApiJsonSettings.Use(new JsonSerializerSettings
    {
        NullValueHandling = NullValueHandling.Ignore
    });

    public OrdersClient(string baseUrl, string bearerToken)
    {
        __SetEndPoint(baseUrl);                                   // base URL for relative paths
        Authentication = new RestApiBearerAccessTokenAuthentication(bearerToken);
        CustomRequestHeaders.Add(new RestApiHeader("X-Client", "orders-app"));
    }

    // GET /orders/{id}  ->  Order   (no request body: use the shared dummy)
    public Task<Order> GetOrderAsync(string id, CancellationToken cancellationToken = default)
    {
        using var options = new RestApiTransmitAsyncOptions(GetDataAsync)
        {
            CancellationContext = CancellationContext.CreateMergedCancellationContext(cancellationToken, TimeSpan.FromSeconds(15))
        };
        return dummy.SendDummyReceiveAsJsonAsync<Order>($"orders/{id}", options);
    }

    // GET /orders?status=open&page=2  ->  List<Order>
    public Task<List<Order>> ListOrdersAsync(OrderQuery query)
    {
        using var options = new RestApiTransmitAsyncOptions(GetDataAsync);
        return query.SendObjectAsQueryStringReceiveAsJsonAsync<OrderQuery, List<Order>>("orders", options);
    }

    // POST /orders  (JSON body)  ->  Order
    public Task<Order> CreateOrderAsync(CreateOrderRequest request, string correlationId)
    {
        using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
        {
            ExceptionHandlePolicy = RestApiExceptionHandlePolicy.ThrowException
        };
        options.AdditionalRequestHeaders.Add(new RestApiHeader("X-Correlation-Id", correlationId));
        return request.SendObjectAsJsonAsync<CreateOrderRequest, Order>(AbsoluteUrl("orders"), options);
    }

    // PUT /orders/{id}  (JSON body)  ->  Order
    public Task<Order> UpdateOrderAsync(string id, CreateOrderRequest request)
    {
        using var options = new RestApiTransmitAsyncOptions(PutDataAsync);
        return request.SendObjectAsJsonAsync<CreateOrderRequest, Order>($"orders/{id}", options);
    }

    // PATCH /orders/{id}  (JSON body)  ->  Order, retrying while the service answers 503
    public Task<Order> PatchOrderAsync(string id, PatchOrderRequest request)
    {
        using var options = new RestApiTransmitAsyncOptions(PatchDataAsync);
        options.ResponseHandlePolicyList.Add(
            RestApiResponseHandlePolicyRetry.RetryIfCondition(
                retryCount: 3,
                delay: TimeSpan.FromSeconds(1),
                customValidator: _ => false,
                httpStatusCodes: [HttpStatusCode.ServiceUnavailable]));
        return request.SendObjectAsJsonAsync<PatchOrderRequest, Order>($"orders/{id}", options);
    }

    // DELETE /orders/{id}  ->  raw response text
    public Task<string> DeleteOrderAsync(string id)
    {
        using var options = new RestApiTransmitAsyncOptions(DeleteDataAsync)
        {
            ThrowErrorOnEmptyResponse = false      // a 204 No Content has no body
        };
        return DeleteDataAsync(null, $"orders/{id}", options);
    }
}

public sealed class CreateOrderRequest
{
    public string Sku { get; set; }
    public int Quantity { get; set; }
}

public sealed class PatchOrderRequest
{
    public string Status { get; set; }
}

public sealed class OrderQuery
{
    public string Status { get; set; }
    public int Page { get; set; }
}

public sealed class Order
{
    public string Id { get; set; }
    public string Status { get; set; }
}
```

### ۳. استفاده از کلاینت

```csharp
var client = new OrdersClient("https://api.example.com/v1", token);

Order created = await client.CreateOrderAsync(new CreateOrderRequest { Sku = "ABC-1", Quantity = 2 }, Guid.NewGuid().ToString());
Order loaded  = await client.GetOrderAsync(created.Id);
Order patched = await client.PatchOrderAsync(created.Id, new PatchOrderRequest { Status = "paid" });
List<Order> open = await client.ListOrdersAsync(new OrderQuery { Status = "open", Page = 2 });
string deleted = await client.DeleteOrderAsync(created.Id);
```

نکات:

- `__SetEndPoint` آدرس پایه را تعیین می‌کند. `AbsoluteUrl` اگر URL با `http` شروع شود آن را بدون تغییر برمی‌گرداند؛ در غیر این صورت آن را به آدرس پایه می‌چسباند. مسیرهای نسبی که به متدهای ارسال داده می‌شوند نیز به همین شکل resolve می‌شوند.
- دادن یک متد نمونه مانند `PostDataAsync` به `new RestApiTransmitAsyncOptions(...)` به گزینه‌ها اجازه می‌دهد کلاینت مالک را پیدا کنند، بنابراین `ResponseHandlePolicyList` و execution context کلاینت اعمال می‌شوند.
- `dummy` همان `DummySerializable` مشترک wrapper است که برای درخواست‌های بدون بدنه استفاده می‌شود.
- برای هر متد کمکی یک نسخه همگام وجود دارد (`SendObjectAsJson`، ‏`GetData`، ‏`PostData`، ...). متدهای ارسال و متدهای کمکی همگام، timeout را به‌صورت آرگومان `TimeSpan` می‌گیرند.
- `DeleteDataAsync` با محتوای خود مانند GET رفتار می‌کند: مقدار غیرخالی به query string تبدیل می‌شود. وقتی یک DELETE باید بدنه داشته باشد از `DeleteDataWithBodyAsync` استفاده کنید.

### ۴. query string، هدرها و گزینه‌های هر فراخوانی

```csharp
public sealed class CatalogClient : RestApiClientAbstractWrapper
{
    static CatalogClient() => RestApiJsonSettings.Use(new JsonSerializerSettings());

    public CatalogClient(string baseUrl, string apiKey)
    {
        __SetEndPoint(baseUrl);
        CustomRequestHeaders.Add(new RestApiHeader("X-Api-Key", apiKey));   // every request
    }

    public Task<SearchResponse> SearchAsync(SearchRequest request, string language)
    {
        using var options = new RestApiTransmitAsyncOptions(GetDataAsync)
        {
            ThrowErrorOnEmptyResponse = false,
            ExceptionHandlePolicy = new RestApiExceptionHandlePolicyIgnoreAndReturnResponse([HttpStatusCode.NotFound])
        };
        options.AdditionalRequestHeaders.Add(new RestApiHeader("Accept-Language", language)); // this call only
        return request.SendObjectAsQueryStringReceiveAsJsonAsync<SearchRequest, SearchResponse>("search", options);
    }
}

public sealed class SearchRequest
{
    [JsonProperty("q")]
    public string Query { get; set; }
    public int Page { get; set; }
}

public sealed class SearchResponse
{
    public int Total { get; set; }
}
```

ترتیب هدرها برای درخواست wrapper: ‏`Accept-Encoding: gzip, deflate` (به‌طور خودکار اضافه می‌شود)، سپس `CustomRequestHeaders`، سپس `AdditionalRequestHeaders` و سپس هدر احراز هویت.

### ۵. احراز هویت، سیاست‌ها، timeout و خطاها

کلاینتی که با client credentials وارد می‌شود، توکن خود را هنگام `401` تازه می‌کند، خطاهای گذرا را دوباره امتحان می‌کند و هنگام شکست استثنا پرتاب می‌کند:

```csharp
using System;
using System.Net;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RestApiCommunication.Client;
using RestApiCommunication.Exceptions;
using RestApiCommunication.Exceptions.ExceptionHandlePolicy;
using RestApiCommunication.Extensions;
using RestApiCommunication.Model;
using RestApiCommunication.Model.Authentication;
using RestApiCommunication.Model.ResponseHandlePolicies.Retry;
using RestApiCommunication.Model.TransmitOptions;
using RestApiCommunication.Serializing.Serializable;

public sealed class TokenStore
{
    private string current;

    public string GetOrRefresh(bool force)
    {
        if (force || current is null)
            current = "token-from-login";   // call your token endpoint here
        return current;
    }
}

public sealed class BillingClient : RestApiClientAbstractWrapper
{
    private readonly TokenStore tokens = new();

    static BillingClient() => RestApiJsonSettings.Use(new JsonSerializerSettings());

    public BillingClient(string baseUrl)
    {
        __SetEndPoint(baseUrl);

        Authentication = new RestApiBearerAccessTokenAuthentication(forceOverwrite =>
            new RestApiAccessToken { Token = tokens.GetOrRefresh(forceOverwrite) })
        {
            RetryIfUnauthorizedAccessPolicyDefined = true   // let the default 401 policy refresh and retry
        };
    }

    public async Task<Invoice> GetInvoiceAsync(string id)
    {
        using var options = new RestApiTransmitAsyncOptions(GetDataAsync)
        {
            CancellationContext = CancellationContext.FromTimeout(TimeSpan.FromSeconds(20)),
            ExceptionHandlePolicy = RestApiExceptionHandlePolicy.ThrowException
        };

        options.ResponseHandlePolicyList.Add(
            RestApiResponseHandlePolicyRetry.RetryIfCondition(
                retryCount: 2,
                delay: TimeSpan.FromMilliseconds(500),
                customValidator: _ => false,
                httpStatusCodes: [HttpStatusCode.BadGateway, HttpStatusCode.ServiceUnavailable, HttpStatusCode.GatewayTimeout]));

        try
        {
            return await dummy.SendDummyReceiveAsJsonAsync<Invoice>($"invoices/{id}", options);
        }
        catch (RestApiTransmitFailedException ex)
        {
            Console.WriteLine($"Invoice {id} failed: {(int)ex.StatusCode} {ex.StatusCode} at {ex.Target}");
            throw;
        }
        catch (RestApiTimeoutException ex)
        {
            Console.WriteLine($"Invoice {id} timed out (caller cancelled: {ex.CallerCancelled})");
            throw;
        }
    }

    // OAuth-style token request: form-urlencoded body, JSON response
    public Task<TokenResponse> RequestTokenAsync(string clientId, string clientSecret)
    {
        var form = new FormUrlEncodedSerializable(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = clientId,
            ["client_secret"] = clientSecret
        });

        using var options = new RestApiTransmitAsyncOptions(PostDataAsync);
        return form.SendObjectAsFormUrlEncodedReceiveAsJsonAsync<FormUrlEncodedSerializable, TokenResponse>("oauth/token", options);
    }
}

public sealed class Invoice
{
    public string Id { get; set; }
    public decimal Amount { get; set; }
}

public sealed class TokenResponse
{
    [JsonProperty("access_token")]
    public string AccessToken { get; set; }
}
```

### API سطح پایین: `RestApiClient`، ‏`RestApiRequest`، ‏`RestApiResponse`

وقتی به کد وضعیت و هدرها نیاز دارید یا می‌خواهید بدنه خام بفرستید، مستقیماً از `RestApiClient` استفاده کنید. این کلاس هرگز بررسی وضعیت یا سیاست مدیریت استثنای wrapper را اعمال نمی‌کند، بنابراین هر وضعیتی به شما برگردانده می‌شود:

```csharp
using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using RestApiCommunication.Client;
using RestApiCommunication.Enums;
using RestApiCommunication.Extensions;
using RestApiCommunication.MessageInspector;
using RestApiCommunication.Model;
using RestApiCommunication.Model.TransmitOptions;

using var transmitOptions = new RestApiTransmitAsyncOptions((_, _, _) => Task.FromResult(string.Empty))
{
    ThrowErrorOnEmptyResponse = false
};

var clientOptions = new RestApiClientOptions(transmitOptions)
{
    Encoding = System.Text.Encoding.UTF8,
    AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
};

using var client = new RestApiClient(clientOptions, new RestApiDummyMessageInspector());

// GET
var get = new RestApiRequest
{
    Url = "https://api.example.com/v1/orders/42",
    AcceptContentType = RestApiContentType.Json
};
get.AddHeader("Authorization", "Bearer <token>");
RestApiResponse getResponse = await client.GetAsync(get, transmitOptions);

// POST with a JSON body
var post = new RestApiRequest
{
    Url = "https://api.example.com/v1/orders",
    ContentType = RestApiContentType.Json,
    Content = "{\"sku\":\"ABC-1\",\"quantity\":2}"
};
RestApiResponse postResponse = await client.PostAsync(post, transmitOptions);

// PUT, PATCH and DELETE
RestApiResponse putResponse = await client.PutAsync(
    new RestApiRequest { Url = "https://api.example.com/v1/orders/42", ContentType = RestApiContentType.Json, Content = "{\"quantity\":3}" },
    transmitOptions);
RestApiResponse patchResponse = await client.PatchAsync(
    new RestApiRequest { Url = "https://api.example.com/v1/orders/42", ContentType = RestApiContentType.Json, Content = "{\"status\":\"paid\"}" },
    transmitOptions);
RestApiResponse deleteResponse = await client.DeleteAsync(
    new RestApiRequest { Url = "https://api.example.com/v1/orders/42" }, transmitOptions);

// GET with a query string: for GET/DELETE/HEAD the Content is appended to the URL
RestApiResponse searchResponse = await client.GetAsync(
    new RestApiRequest { Url = "https://api.example.com/v1/orders", Content = "status=open&page=2" }, transmitOptions);

Console.WriteLine($"{(int)postResponse.StatusCode} {postResponse.StatusCode}: {postResponse.Content}");
Console.WriteLine(getResponse.IsSuccessStatusCode);
Console.WriteLine(getResponse.RequestTarget);
foreach (var header in getResponse.Headers)
    Console.WriteLine($"{header.Name}: {header.Value}");
```

آپلود multipart با `HttpContent` سفارشی:

```csharp
var transmitOptions = new RestApiTransmitAsyncOptions((_, _, _) => Task.FromResult(string.Empty));
using var client = new RestApiClient(new RestApiClientOptions(transmitOptions), new RestApiDummyMessageInspector());

var multipart = new MultipartFormDataContent();
multipart.Add(new StringContent("report"), "title");
multipart.Add(new ByteArrayContent(File.ReadAllBytes("report.pdf")), "file", "report.pdf");

RestApiResponse uploadResponse = await client.PostAsync(
    new RestApiRequest { Url = "https://api.example.com/v1/uploads", CustomHttpContent = multipart },
    transmitOptions);
```

کوکی‌ها و hookهای درخواست:

```csharp
var request = new RestApiRequest { Url = "https://api.example.com/v1/session" };
request.Cookies.Add(new RestApiCookie("session", "abc123"));
request.OnBeforeRequest = message => Console.WriteLine($"Sending {message.Method} {message.RequestUri}");
request.OnAfterResponse = message => Console.WriteLine($"Received {(int)message.StatusCode}");
```

- `RestApiClientExtensions` متدهای `Get/GetAsync`، ‏`Post/PostAsync`، ‏`Put/PutAsync`، ‏`Patch/PatchAsync`، ‏`Delete/DeleteAsync`، ‏`Head`، ‏`Options`، ‏`Trace`، ‏`Copy`، ‏`Merge` و `Search` را (همگام و ناهمگام) اضافه می‌کند.
- برای GET، ‏DELETE و HEAD، مقدار غیرخالی `RestApiRequest.Content` به‌عنوان query string به URL اضافه می‌شود.
- `RestApiRequest.CustomHttpContent` هر `HttpContent` دلخواهی (مثلاً `MultipartFormDataContent`) را برای هر متدی ارسال می‌کند.
- `RestApiClient` روی کدهای وضعیت غیر 2xx استثنا پرتاب نمی‌کند؛ خودتان `StatusCode` را بررسی کنید. وقتی بدنه خالی باشد و `ThrowErrorOnEmptyResponse` برابر `true` باشد (پیش‌فرض)، `RestApiEmptyResponseException` پرتاب می‌شود.
- `RestApiClient` برای سازگاری `IDisposable` را پیاده‌سازی می‌کند؛ نمونه‌های `HttpClient` زیرین توسط `RestApiHttpClientFactory` در pool نگهداری می‌شوند.

## مرجع متدهای کمکی ارسال

همه متدهای کمکی، extension method در `RestApiCommunication.Extensions.TransmitExtensions` هستند. هر کدام گزینه‌های ارسال را clone می‌کند و سریالایزر و نوع محتوا را بازنویسی می‌کند، بنابراین شیء گزینه‌ای که می‌دهید تغییر نمی‌کند.

| متد کمکی (نسخه ناهمگام) | نسخه همگام می‌گیرد | درخواست | پاسخ به‌صورت |
| --- | --- | --- | --- |
| `SendObjectAsJsonAsync<TIn, TOut>` | `timeout` | JSON ‏(`application/json`) | JSON |
| `SendObjectAsJsonTextAsync<TIn, TOut>` | `timeout` | JSON ‏(`text/json`) | JSON |
| `SendObjectAsXmlAsync<TIn, TOut>` | `timeout` | XML ‏(`application/xml`) | XML |
| `SendObjectAsXmlTextAsync<TIn, TOut>` | `timeout` | XML ‏(`text/xml`) | XML |
| `SendObjectAsSoapMessageAsync<TIn, TOut>` | `timeout` | پوش SOAP | `RestApiResponseSoapEnvelope<TOut>` |
| `SendObjectAsSoapContentAsync<TIn, TOut>` | `timeout` | پوش SOAP | `TOut` |
| `SendObjectAsGraphQLAsync<TIn, TOut>` | `timeout` | بدنه JSON مربوط به GraphQL | ‏`data` پاسخ GraphQL |
| `SendObjectAsFormUrlEncodedReceiveAsJsonAsync<TIn, TOut>` | `timeout` | ‏form-urlencoded | JSON |
| `SendObjectAsQueryStringReceiveAsJsonAsync<TIn, TOut>` | `timeout` | ‏query string | JSON |
| `SendObjectAsQueryStringReceiveAsJsonTextAsync<TIn, TOut>` | `timeout` | ‏query string | JSON ‏(با Accept برابر `text/json`) |
| `SendObjectAsQueryStringReceiveAsPlainTextAsync<TIn>` | `timeout` | ‏query string | ‏`string` خام |
| `SendDummyReceiveAsJsonAsync<TOut>` | `timeout` | هیچ (`DummySerializable`) | JSON |
| `SendObjectAsync<TIn, TOut>` | `timeout` | طبق تنظیم گزینه‌ها | طبق تنظیم گزینه‌ها |
| `ReceiveAsWrappedTypedResponseAsync<TIn, TOut>` | `timeout` | از طریق delegate ارسال داده‌شده | `RestApiTypedResponseWrapper<TOut>` |

`TIn` و `TOut` باید نوع ارجاعی باشند (`where T : class`). نسخه‌های همگام امضای `helper(this TInput request, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)` دارند.

متدهای ارسال wrapper که متدهای کمکی (یا کد خودتان) می‌توانند هدف بگیرند:

| متد | فعل HTTP | توضیحات |
| --- | --- | --- |
| `GetData` / `GetDataAsync` | GET | محتوا به query string تبدیل می‌شود |
| `PostData` / `PostDataAsync` | POST | محتوا بدنه است |
| `PutData` / `PutDataAsync` | PUT | محتوا بدنه است |
| `PatchData` / `PatchDataAsync` | PATCH | محتوا بدنه است |
| `DeleteData` / `DeleteDataAsync` | DELETE | محتوا به query string تبدیل می‌شود |
| `DeleteDataWithBodyAsync` | DELETE | محتوا به‌عنوان بدنه ارسال می‌شود (فقط ناهمگام) |
| `PostMultipart`، ‏`PutMultipart`، ‏`PatchMultipart` ‏(+ `Async`) | POST، ‏PUT، ‏PATCH | یک `HttpContent` می‌گیرند |

## مرجع گزینه‌های ارسال

`RestApiTransmitOptions` (همگام) و `RestApiTransmitAsyncOptions` (ناهمگام) از `RestApiBaseTransmitOptions` مشتق می‌شوند و `IRestApiTransmitOptions` را پیاده‌سازی می‌کنند.

| عضو | پیش‌فرض | کاربرد |
| --- | --- | --- |
| `Serializer` / `Deserializer` | `Json` | قالب درخواست/پاسخ (`RestApiSerializerType`) |
| `RequestContentType` / `ResponseContentType` | `Json` | ‏`Content-Type` ارسالی / ‏`Accept` درخواستی (`RestApiContentType`) |
| `Authentication` | `null` | احراز هویت مخصوص یک فراخوانی، که بر احراز هویت کلاینت غلبه می‌کند |
| `AdditionalRequestHeaders` | خالی | هدرهای اضافی برای این فراخوانی |
| `ExceptionHandlePolicy` | `IgnoreAndReturnResponse` | رفتار در برابر پاسخ‌های ناموفق و استثناها |
| `ResponseHandlePolicyList` | ‏get-token-and-retry برای 401، ‏redirect apply ‏(۳ بار)، به‌علاوه لیست wrapper | سیاست‌هایی که پس از هر پاسخ اجرا می‌شوند |
| `ThrowErrorOnSerializationError` | `true` | پرتاب `RestApiSerializationException<T>` هنگام خطای سریالایزیشن درخواست |
| `ThrowErrorOnDeserializationError` | `true` | پرتاب `RestApiDeserializationException<T>` هنگام خطای parse پاسخ |
| `ThrowErrorOnEmptyResponse` | `true` | پرتاب `RestApiEmptyResponseException` برای بدنه خالی |
| `ResponseEncoding` | `null` | تحمیل encoding مورد استفاده برای decode بدنه پاسخ (نکته پایین را ببینید) |
| `SoapOptions` | `null` | نسخه SOAP، ‏action، هدرها و گزینه‌های پوش |
| `SslProtocolType` | پیش‌فرض | انتخاب پروتکل TLS (نکته پایین را ببینید) |
| `CompletionOption` | `ResponseContentRead` | ‏`ResponseHeadersRead` خواندن بدنه را رد می‌کند |
| `LogResponseBodyOnlyOnFailure` | `false` | حذف بدنه پاسخ‌های موفق از لاگ |
| `UnescapeCharactersInLog` | `true` | ‏unescape کردن بدنه ثبت‌شده در لاگ |
| `ReportedStatusResolver` | `null` | گزارش وضعیت متفاوت به message inspector بر اساس بدنه |
| `CancellationContext` | `null` | ‏timeout و توکن لغو (`CancellationContext`) |
| `CustomActionBeforeSerialization`، ‏`CustomActionAfterSerialization`، ‏`CustomActionBeforeDeserialization`، ‏`CustomActionAfterDeserialization` | `null` | ‏hookهای اطراف (دی)سریالایزیشن |
| `CustomValidatorAfterSerialization`، ‏`CustomValidatorBeforeDeserialization` | `null` | ‏hookهای اعتبارسنجی روی درخواست سریالایزشده / پاسخ خام |
| `AbstractWrapper` | از delegate بازیابی می‌شود | کلاینت مالک |

```csharp
using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
{
    CancellationContext = CancellationContext.CreateMergedCancellationContext(cancellationToken, TimeSpan.FromSeconds(30)),
    ThrowErrorOnEmptyResponse = false,
    ExceptionHandlePolicy = RestApiExceptionHandlePolicy.ThrowException
};
options.AdditionalRequestHeaders.Add(new RestApiHeader("X-Correlation-Id", correlationId));
```

- `RestApiTransmitOptions` و `RestApiTransmitAsyncOptions` چون ممکن است مالک یک `CancellationContext` باشند `IDisposable` هستند؛ آن‌ها را با `using` بسازید.
- **نکته clone:** متدهای کمکی مخصوص هر قالب، گزینه‌ها را clone می‌کنند و clone بیشتر اعضا را کپی می‌کند اما `ResponseEncoding` و `SslProtocolType` را **نه**. اگر به یکی از این دو نیاز دارید، ‏`SendObjectAsync`/`SendObject` پایه را با گزینه‌هایی صدا بزنید که `Serializer`/`Deserializer` آن‌ها را خودتان تنظیم کرده‌اید، یا از `RestApiClient` سطح پایین استفاده کنید.
- `ResponseHandlePolicyList` بین یک شیء گزینه‌ها و cloneهایش به‌صورت ارجاعی مشترک است، و تلاش مجدد با همان لیست دوباره اجرا می‌شود، پس شمارنده‌های سیاست بین تلاش‌های یک فراخوانی مشترک‌اند.

## سریالایزیشن و نوع محتوا

- **JSON** — ‏Newtonsoft.Json با تنظیمات `RestApiJsonSettings.Use`.
- **XML** — ‏`XmlSerializer` از طریق `RestApiXmlWriter`.
- **SOAP** — درخواست در یک پوش SOAP قرار می‌گیرد (`RestApiSoapOptions`: ‏`SoapVersion`، ‏`SoapAction`، ‏`Headers`، ‏namespaceها)؛ ‏`SendObjectAsSoapMessageAsync` پوش را برمی‌گرداند تا بتوانید `Body.Content` را بخوانید.
- **GraphQL** — شیء درخواست باید `ISerializable` را پیاده‌سازی کند؛ نتیجه `Serialize()` آن به فیلد `query` تبدیل می‌شود. وجود `errors` در GraphQL باعث `RestApiDeserializationException<T>` می‌شود.
- **Form-urlencoded** — یک `FormUrlEncodedSerializable`، یک `ISerializable` یا یک `IEnumerable<KeyValuePair<string, string>>` بدهید.
- **Query string** — پراپرتی‌های public به جفت‌های `key=value` تبدیل می‌شوند؛ ‏`[JsonProperty("name")]` نام کلید را عوض می‌کند، ‏`[JsonIgnore]` آن را حذف می‌کند و `[RestApiQueryStringNameOnly]` یک پرچم تنها (`&flag`) تولید می‌کند.
- **خام** — ‏`RestApiSerializerType.Custom` هر چیزی را که `ISerializable.Serialize()` برگرداند ارسال می‌کند.

جزئیات کامل و نمونه‌ها: [docs/fa/serialization.md](docs/fa/serialization.md).

## مرجع احراز هویت

`Authentication` را روی کلاینت (همه فراخوانی‌ها) یا روی گزینه‌های ارسال (یک فراخوانی) تنظیم کنید. همه نوع‌ها در `RestApiCommunication.Model.Authentication` قرار دارند.

| نوع | نتیجه |
| --- | --- |
| `RestApiBasicUserNamePasswordAuthentication(userName, password)` | `Authorization: Basic base64(user:password)` |
| `RestApiBearerUserNamePasswordAuthentication(userName, password)` | `Authorization: Bearer base64(user:password)` |
| `RestApiCustomNameUserNamePasswordAuthentication(userName, password, customName)` | `Authorization: <customName> base64(user:password)` |
| `RestApiBasicAccessTokenAuthentication(token)` یا `(delegate)` | `Authorization: Basic <token>` |
| `RestApiBearerAccessTokenAuthentication(token)` یا `(delegate)` | `Authorization: Bearer <token>` |
| `RestApiNoPrefixAccessTokenAuthentication(token)` یا `(delegate)` | `Authorization: <token>` |
| `RestApiCustomNameAccessTokenAuthentication(token, customName)` یا `(delegate, customName)` | `Authorization: <customName> <token>` |
| `RestApiAsyncBearerAccessTokenAuthentication(asyncDelegate)` | `Authorization: Bearer <token>` (فقط فراخوانی‌های ناهمگام) |
| `RestApiNetworkCredentialAuthentication(userName, password, domain)` | اعتبارنامه handler (مثلاً NTLM/Negotiate)، بدون هدر |

```csharp
Authentication = new RestApiBasicUserNamePasswordAuthentication("user", "password");
Authentication = new RestApiBearerAccessTokenAuthentication(token);
Authentication = new RestApiBearerAccessTokenAuthentication(force => new RestApiAccessToken { Token = tokenStore.Get(force) });
Authentication = new RestApiNoPrefixAccessTokenAuthentication(token);
Authentication = new RestApiCustomNameAccessTokenAuthentication(token, "Token");
Authentication = new RestApiNetworkCredentialAuthentication("user", "password", "DOMAIN");
```

`RestApiAsyncBearerAccessTokenAuthentication` یک delegate توکن ناهمگام می‌گیرد و فقط با متدهای ارسال ناهمگام کار می‌کند. [docs/fa/policies-and-error-handling.md](docs/fa/policies-and-error-handling.md#احراز-هویت) را ببینید.

## مرجع سیاست‌های مدیریت پاسخ

پس از هر پاسخ، سیاست‌های `ResponseHandlePolicyList` به ترتیب لیست اجرا می‌شوند. به‌طور پیش‌فرض این لیست شامل موارد زیر است:

1. `RestApiResponseHandlePolicyUnauthorizedAccess.GetTokenAndRetryDefaultSettings` — هنگام `401`، توکن را از طریق delegate احراز هویت تازه و دوباره تلاش می‌کند (۵ تلاش مجدد، با فاصله ۵ ثانیه)، به شرطی که درخواست از احراز هویت توکنی با `RetryIfUnauthorizedAccessPolicyDefined = true` استفاده کند.
2. `RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings` — هنگام `302`/`307`، هدر `Location` را دنبال می‌کند (تا ۳ بار). ‏`AllowAutoRedirect` در `RestApiClientOptions` به‌طور پیش‌فرض `false` است، بنابراین redirectها به این سیاست می‌رسند.

| سیاست | factory / نمونه | محرک پیش‌فرض |
| --- | --- | --- |
| تلاش مجدد | `RestApiResponseHandlePolicyRetry.RetryIfEmptyDefaultSettings` | بدنه خالی؛ ۵ تلاش مجدد، با فاصله ۵ ثانیه |
| تلاش مجدد | `RestApiResponseHandlePolicyRetry.RetryIfEmpty(retryCount, delay, httpStatusCodes, customActionToRunBeforeRetry)` | بدنه خالی یا یکی از وضعیت‌های فهرست‌شده |
| تلاش مجدد | `RestApiResponseHandlePolicyRetry.RetryIfCondition(retryCount, delay, customValidator, httpStatusCodes, customActionToRunBeforeRetry)` | ‏validator مقدار `true` برگرداند یا یکی از وضعیت‌های فهرست‌شده |
| redirect | `RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings` | ‏`302`/`307`؛ دنبال کردن تا ۳ بار |
| redirect | `RestApiResponseHandlePolicyRedirect.ApplyRedirection(retryCount)` | ‏`302`/`307`؛ دنبال کردن تا `retryCount` بار |
| redirect | `RestApiResponseHandlePolicyRedirect.IgnoreAndReturnResponse` | ‏`302`/`307`؛ برگرداندن بدون تغییر |
| redirect | `RestApiResponseHandlePolicyRedirect.ThrowException` | ‏`302`/`307`؛ پرتاب استثنا |
| عدم احراز هویت | `RestApiResponseHandlePolicyUnauthorizedAccess.GetTokenAndRetryDefaultSettings` | ‏`401`؛ تازه‌سازی و تلاش مجدد، ۵ بار، با فاصله ۵ ثانیه |
| عدم احراز هویت | `RestApiResponseHandlePolicyUnauthorizedAccess.GetTokenAndRetry(retryCount, delay)` | ‏`401`؛ محدودیت‌های سفارشی |
| عدم احراز هویت | `RestApiResponseHandlePolicyUnauthorizedAccess.IgnoreAndReturnResponse` | ‏`401`؛ برگرداندن بدون تغییر |
| عدم احراز هویت | `RestApiResponseHandlePolicyUnauthorizedAccess.ThrowException` | ‏`401`؛ پرتاب استثنا |

```csharp
using var options = new RestApiTransmitAsyncOptions(GetDataAsync);
options.ResponseHandlePolicyList.Add(
    RestApiResponseHandlePolicyRetry.RetryIfCondition(
        retryCount: 3,
        delay: TimeSpan.FromSeconds(2),
        customValidator: body => body.Contains("\"status\":\"pending\"")));
```

[docs/fa/policies-and-error-handling.md](docs/fa/policies-and-error-handling.md) را ببینید.

## مرجع سیاست‌های مدیریت استثنا

`RestApiExceptionHandlePolicy` (فضای نام `RestApiCommunication.Exceptions.ExceptionHandlePolicy`) تعیین می‌کند wrapper وقتی لایه انتقال یک استثنای غیرکتابخانه‌ای پرتاب می‌کند یا پاسخ ناموفق برمی‌گرداند چه کند. پاسخ زمانی «ناموفق» است که وضعیت آن چیزی غیر از `200 OK`، ‏`201 Created` یا `202 Accepted` باشد.

| سیاست | هنگام استثنا | هنگام پاسخ ناموفق |
| --- | --- | --- |
| `RestApiExceptionHandlePolicy.IgnoreAndReturnResponse` (پیش‌فرض) | دوباره پرتاب می‌کند | بدنه پاسخ را برمی‌گرداند |
| `new RestApiExceptionHandlePolicyIgnoreAndReturnResponse([status codes])` | دوباره پرتاب می‌کند | برای کدهای فهرست‌شده `RestApiTransmitFailedException` پرتاب می‌کند، در غیر این صورت بدنه را برمی‌گرداند |
| `RestApiExceptionHandlePolicy.ReturnNull` | ‏`null` برمی‌گرداند | ‏`null` برمی‌گرداند |
| `RestApiExceptionHandlePolicy.ThrowException` | دوباره پرتاب می‌کند | ‏`RestApiTransmitFailedException` یا برای fault مربوط به SOAP ‏`RestApiSoapFaultException` پرتاب می‌کند |

استثناهایی که از `RestApiException` مشتق می‌شوند (timeoutها، پاسخ‌های خالی، شکست ارسال، خطاهای (دی)سریالایزیشن) صرف‌نظر از سیاست مدیریت استثنا از wrapper عبور می‌کنند.

## انواع استثنا

| استثنا | مشتق از | چه زمانی پرتاب می‌شود | اعضای مفید |
| --- | --- | --- | --- |
| `RestApiException` | `Exception` | کلاس پایه استثناهای کتابخانه | |
| `RestApiTransmitFailedException` | `RestApiException` | پاسخ ناموفق و سیاستی که استثنا پرتاب می‌کند | `StatusCode`، ‏`Content`، ‏`Target` |
| `RestApiTransmitFailedUnauthorizedException` | `RestApiTransmitFailedException` | سیاست 401 استثنا پرتاب کند، یا سهمیه تلاش مجدد/redirect تمام شود | `Content` |
| `RestApiTransmitFailedRedirectException` | `RestApiTransmitFailedException` | سیاست پرتاب استثنای redirect (مسیر همگام) | `Content` |
| `RestApiEmptyResponseException` | `RestApiException` | بدنه خالی با `ThrowErrorOnEmptyResponse = true` | `RawRequest` |
| `RestApiSerializationException<T>` | `RestApiException` | سریالایزیشن درخواست شکست بخورد | |
| `RestApiDeserializationException<T>` | `RestApiException` | دیسریالایزیشن پاسخ شکست بخورد | `Content` |
| `RestApiSoapFaultException` | `RestApiDeserializationException<object>` | ‏SOAP fault در پاسخ | `FaultCode`، ‏`SubCode`، ‏`Reason`، ‏`FaultActor`، ‏`AdditionalDetails` |
| `RestApiTimeoutException` | `RestApiException` | مهلت زمانی تمام شود | `CallerCancelled` |
| `RestApiSemaphoreOverflowTimeoutException` | `RestApiTimeoutException` | ‏timeout هنگام انتظار برای ظرفیت همزمانی | |
| `RestApiCancelledBeforeTransmitException` | `RestApiTimeoutException` | توکن فراخواننده پیش از ارسال لغو شده باشد | |

پیام `RestApiTransmitFailedException` شامل وضعیت، مقصد و یک قطعه تک‌خطی و ماسک‌شده از بدنه (تا ۵۱۲ کاراکتر) است؛ `Content` کل بدنه را نگه می‌دارد.

## timeout و لغو (cancellation)

متدهای همگام wrapper یک `TimeSpan timeout` می‌گیرند. برای فراخوانی‌های ناهمگام `CancellationContext` را تنظیم کنید:

```csharp
using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
{
    CancellationContext = CancellationContext.CreateMergedCancellationContext(cancellationToken, TimeSpan.FromSeconds(15))
};
```

- `CancellationContext.FromTimeout(timeout)` — فقط مهلت زمانی.
- `new CancellationContext(token, timeout)` — توکن فراخواننده پیوندخورده با یک مهلت اختیاری.
- `CancellationContext.CreateMergedCancellationContext(callerToken, timeout)` — ترکیب درست را انتخاب می‌کند؛ timeout برابر `null` یا نامثبت یعنی «فقط توکن فراخواننده».
- وقتی هیچ timeout در جایی تنظیم نشده باشد، لایه انتقال به ۱۸۰ ثانیه برمی‌گردد.

تمام شدن مهلت باعث `RestApiTimeoutException` می‌شود. اگر توکن فراخواننده هنگام رسیدن فراخوانی به لایه انتقال از قبل لغو شده باشد، `RestApiCancelledBeforeTransmitException` پرتاب می‌شود و چیزی ارسال نمی‌شود. اگر فراخواننده هنگام در جریان بودن درخواست آن را لغو کند، استثنای timeout دارای `CallerCancelled = true` است.

## هدرهای پراکسی رله

وقتی `ProxyUrl` روی کلاینت تنظیم شده باشد، درخواست به پراکسی فرستاده می‌شود و URL مقصد اصلی در یک هدر درخواست (به‌صورت URL-encoded) حمل می‌شود. به‌طور پیش‌فرض نام این هدر `x-proxy` است؛ مقصدهای طولانی‌تر از ۲۰۰ کاراکتر بین `x-proxy-segments-0`، ‏`x-proxy-segments-1` و ... تقسیم می‌شوند. این هدرها همیشه از هدرهای درخواست ثبت‌شده در لاگ حذف می‌شوند. در لاگ، URL ثبت‌شده همان مقصد اصلی با پیشوند `~ ` است.

```csharp
public sealed class ProxiedClient : RestApiClientAbstractWrapper
{
    public ProxiedClient(string baseUrl, string relayProxyUrl)
    {
        __SetEndPoint(baseUrl);
        ProxyUrl = relayProxyUrl;
    }
}
```

اگر پراکسی شما پیشوند دیگری انتظار دارد، آن را یک بار هنگام راه‌اندازی و پیش از اولین درخواست پراکسی‌شده تنظیم کنید:

```csharp
using RestApiCommunication.Constants;

RestApiProxyHeaderOptions.Prefix = "x-relay";
```

`RestApiProxyHeaderOptions.DefaultPrefix` برابر `"x-proxy"` است. تنظیم پیشوند خالی `ArgumentException` پرتاب می‌کند.

## لاگ‌گیری، ساخت cURL و ماسک کردن

هر فراخوانی از طریق `IHttpMessageInspector` که به `RestApiClient` داده می‌شود یک لاگ متنی ساخت‌یافته تولید می‌کند (بلوک‌های درخواست و پاسخ با زمان، URL، نام ماشین، هدرها و بدنه). مقادیر حساس در هدرها، کوکی‌ها، query stringها و بدنه‌ها ماسک می‌شوند. نمایشگر HTML یک دستور cURL قابل اجرای مجدد از درخواست ثبت‌شده می‌سازد. ‏`CacheLog` جستجوهای cache را با همان قالب می‌نویسد.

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

[docs/fa/logging-and-masking.md](docs/fa/logging-and-masking.md) را ببینید.

## نمایشگر HTML لاگ

```csharp
var builder = WebApplication.CreateBuilder();
var app = builder.Build();

app.UseLogHtml(options =>
{
    options.PathPrefixes = ["/logs"];
});

app.Run();
```

این میان‌افزار لاگ‌های متنی که به‌صورت `text/plain` سرو می‌شوند را به یک صفحه HTML مستقل با تراکنش‌های جمع‌شونده، درخت‌های JSON/XML، یک دستور cURL ساخته‌شده برای هر درخواست، و کنترل‌های تم، فونت و شکست خط تبدیل می‌کند. تم، فونت و حالت شکست خط انتخاب‌شده را در `localStorage` مرورگر زیر کلیدهای `restapi-log-theme`، ‏`restapi-log-font` و `restapi-log-wrap` به خاطر می‌سپارد. برای دریافت متن اصلی `?raw` را اضافه کنید.

[docs/fa/html-log-viewer.md](docs/fa/html-log-viewer.md) را ببینید.

## تست

`IHttpMessageInspector.CustomTransmitDelegate` / `CustomTransmitDelegateAsync` به تست‌ها اجازه می‌دهند فراخوانی شبکه را با یک stub جایگزین کنند، بنابراین منطق کلاینت بدون سرور قابل تست است:

```csharp
var inspector = new RestApiDummyMessageInspector
{
    CustomTransmitDelegateAsync = (request, options, transmitOptions, cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"id\":\"42\",\"status\":\"created\"}")
        })
};
```

inspector جایگزین را به `MessageInspector` در wrapper اختصاص دهید (این پراپرتی setter از نوع protected دارد، پس آن را از طریق یک زیرکلاس تستی در دسترس قرار دهید یا در سازنده تنظیم کنید).

## پکیج NuGet و انتشار نسخه‌ها

پکیج توسط ورک‌فلوی GitHub Actions به نام [`.github/workflows/publish-nuget.yml`](.github/workflows/publish-nuget.yml) در NuGet.org منتشر می‌شود:

- وقتی یک تگ منطبق با `v*` push شود، یا به‌صورت دستی از طریق **workflow_dispatch** با ورودی اختیاری `version` اجرا می‌شود.
- restore، بیلد (`Release`) و اجرای مجموعه تست را انجام می‌دهد؛ شکست بیلد یا تست انتشار را متوقف می‌کند.
- نسخه پکیج، ورودی `version` است اگر داده شده باشد، در غیر این صورت نام تگ بدون `v` ابتدایی، و در غیر این صورت `<Version>` در `src/RestApiCommunication/RestApiCommunication.csproj`.
- کتابخانه را (همراه با README انگلیسی و `LICENSE`) pack می‌کند و `.nupkg` و پکیج symbol را با استفاده از secret مخزن به نام `NUGET_API_KEY` و با `--skip-duplicate` به `https://api.nuget.org/v3/index.json` push می‌کند.

برای انتشار نسخه جدید، در صورت نیاز `<Version>` را به‌روز کنید و سپس یک تگ push کنید:

```bash
git tag v1.0.1
git push origin v1.0.1
```

## بیلد و تست محلی

```bash
dotnet build RestApiCommunication.slnx
dotnet test RestApiCommunication.slnx
dotnet pack src/RestApiCommunication/RestApiCommunication.csproj -c Release
```

پروژه تست از xUnit v3 استفاده می‌کند.

## راهنماهای تفصیلی

- [معماری](docs/fa/architecture.md) — لایه‌ها، ‏wrapper، لایه انتقال، مدل‌های درخواست/پاسخ، ‏scopeها.
- [سریالایزیشن و نوع محتوا](docs/fa/serialization.md) — ‏JSON، ‏XML، ‏SOAP، ‏GraphQL، ‏form، ‏query string، محتوای خام.
- [سیاست‌ها و مدیریت خطا](docs/fa/policies-and-error-handling.md) — احراز هویت، تلاش مجدد، ‏redirect، ‏401، سیاست‌های استثنا، ‏timeoutها.
- [لاگ‌گیری، ساخت cURL و ماسک کردن](docs/fa/logging-and-masking.md) — ‏inspectorها، قالب لاگ، ماسک کردن، ‏cURL، ‏`CacheLog`.
- [نمایشگر HTML لاگ](docs/fa/html-log-viewer.md) — میان‌افزار، گزینه‌ها، رندر، ترجیحات مرورگر.

نسخه انگلیسی: [README.md](README.md).

## مجوز

این پروژه تحت [مجوز Apache 2.0](LICENSE) منتشر شده است.
