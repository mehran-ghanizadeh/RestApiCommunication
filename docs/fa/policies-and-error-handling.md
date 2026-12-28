**زبان / Language:** فارسی | [English](../policies-and-error-handling.md) · [بازگشت به README](../../README.fa.md)

# سیاست‌ها و مدیریت خطا

این راهنما احراز هویت، سیاست‌های مدیریت پاسخ (تلاش مجدد، ‏redirect، عدم احراز هویت/تازه‌سازی توکن)، سیاست‌های مدیریت استثنا، انواع استثنا، گزارش وضعیت و timeoutها را پوشش می‌دهد.

## فهرست

- [احراز هویت](#احراز-هویت)
- [سیاست‌های مدیریت پاسخ](#سیاستهای-مدیریت-پاسخ)
  - [شرط‌ها](#شرطها)
  - [تلاش مجدد](#تلاش-مجدد)
  - [‏Redirect](#redirect)
  - [عدم احراز هویت / تازه‌سازی توکن](#عدم-احراز-هویت--تازهسازی-توکن)
  - [سیاست‌های سفارشی](#سیاستهای-سفارشی)
- [مدیریت خطا](#مدیریت-خطا)
  - [کدهای وضعیت](#کدهای-وضعیت)
  - [سیاست‌های مدیریت استثنا](#سیاستهای-مدیریت-استثنا)
  - [استثناها](#استثناها)
  - [`ReportedStatusResolver`](#reportedstatusresolver)
- [timeout و لغو](#timeout-و-لغو)
- [جریان تصمیم‌گیری](#جریان-تصمیمگیری)
- [بهترین روش‌ها](#بهترین-روشها)

## احراز هویت

همه انواع احراز هویت از `RestApiAuthentication` مشتق می‌شوند (فضای نام `RestApiCommunication.Model.Authentication`). یکی را روی کلاینت (`Authentication`، برای هر فراخوانی) یا روی گزینه‌های ارسال (`Authentication`، فقط برای همان فراخوانی) تنظیم کنید. مقدار مخصوص فراخوانی اولویت دارد.

| نوع | هدر تولیدشده |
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

انواع توکنی از `RestApiCustomNameAccessTokenAuthentication` مشتق می‌شوند. یک توکن ثابت در delegateی پیچیده می‌شود که همیشه همان را برمی‌گرداند.

delegate توکن امضای `RestApiAccessToken RestApiAccessTokenDelegate(bool forceOverwrite)` دارد. برای گرفتن توکن فعلی با `false` و وقتی سیاست 401 توکن تازه بخواهد با `true` فراخوانی می‌شود:

```csharp
using RestApiCommunication.Model.Authentication;

Authentication = new RestApiBearerAccessTokenAuthentication(forceOverwrite =>
{
    var token = forceOverwrite ? tokenCache.Refresh() : tokenCache.GetOrRefresh();
    return new RestApiAccessToken { Token = token, Expiration = TimeSpan.FromMinutes(30) };
})
{
    RetryIfUnauthorizedAccessPolicyDefined = true   // opt in to refresh-and-retry on 401
};
```

delegate توکن ناهمگام:

```csharp
Authentication = new RestApiAsyncBearerAccessTokenAuthentication(async (forceOverwrite, ct) =>
{
    var token = await tokenService.GetTokenAsync(forceOverwrite, ct);
    return new RestApiAccessToken { Token = token };
})
{
    RetryIfUnauthorizedAccessPolicyDefined = true
};
```

`RestApiAsyncBearerAccessTokenAuthentication` در فراخوانی‌های همگام `InvalidOperationException` پرتاب می‌کند. هنگام 401، سیاست delegate را با `forceOverwrite = true` ‏await می‌کند اما مقدار برگشتی آن را نگه نمی‌دارد؛ درخواست تکرارشده دوباره delegate را با `false` صدا می‌زند. بنابراین delegate باید توکنی را که تازه کرده cache کند و وقتی با `false` فراخوانی شد همان توکن cache شده را برگرداند.

`RestApiAccessToken` دارای `Token`، ‏`Expiration` ‏(`TimeSpan?`) و `HasValue` است. ‏`Expiration` برای cache شما جنبه اطلاع‌رسانی دارد؛ کتابخانه بر اساس آن تازه‌سازی زمان‌بندی نمی‌کند.

اعتبارنامه‌های شبکه روی handler ‏HTTP اعمال می‌شوند و هویت اعتبارنامه بخشی از کلید pool ‏`HttpClient` است، پس اعتبارنامه‌های متفاوت هرگز یک handler را به اشتراک نمی‌گذارند:

```csharp
Authentication = new RestApiNetworkCredentialAuthentication("svc-user", "svc-password", "CORP");
```

هدرهای دلخواه را می‌توان مستقیماً هم اضافه کرد:

```csharp
CustomRequestHeaders.Add(new RestApiHeaderXAuthToken(apiKey));
CustomRequestHeaders.Add(new RestApiHeader("X-Api-Key", apiKey));
```

احراز هویت مخصوص فراخوانی بر احراز هویت کلاینت غلبه می‌کند:

```csharp
using var options = new RestApiTransmitAsyncOptions(GetDataAsync)
{
    Authentication = new RestApiBearerAccessTokenAuthentication(oneOffToken)
};
```

## سیاست‌های مدیریت پاسخ

سیاست مدیریت پاسخ هر پاسخ را پیش از برگرداندن بررسی می‌کند و ممکن است درخواست را دوباره بفرستد. سیاست‌ها `IRestApiResponseHandlePolicy` را پیاده‌سازی می‌کنند و معمولاً از `RestApiBaseResponseHandlePolicy` مشتق می‌شوند. آن‌ها در `ResponseHandlePolicyList` گزینه‌های ارسال قرار دارند و به ترتیب لیست اجرا می‌شوند.

یک شیء گزینه‌های ارسال تازه‌ساخته با این لیست شروع می‌شود:

```text
[
    RestApiResponseHandlePolicyUnauthorizedAccess.GetTokenAndRetryDefaultSettings,
    RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings,
    .. wrapper.ResponseHandlePolicyList
]
```

```text
response ──► policy[0] ──► policy[1] ──► ... ──► policy[n] ──► final response
                 │             │
                 └─ may call execute(options) to re-send; the re-send runs ALL policies again
```

چون ارسال مجدد کل خط لوله را دوباره اجرا می‌کند، سیاست‌ها پاسخ هر تلاش را می‌بینند.

### شرط‌ها

اینکه یک سیاست عمل کند یا نه توسط `Condition` آن (`RestApiResponseHandleCondition`) تعیین می‌شود:

```text
public sealed class RestApiResponseHandleCondition
{
    public List<HttpStatusCode> StatusCodes { get; set; }   // matches the response status
    public List<string> RegexPatterns { get; set; }        // matches the response body
    public Func<string, bool> CustomValidator { get; set; } // matches the response body
    public bool MeetsCondition(RestApiResponse response);   // true when ANY of the three matches
}
```

سه معیار با OR ترکیب می‌شوند. لیست خالی یا validator برابر `null` هرگز مطابقت نمی‌کند.

### تلاش مجدد

`RestApiResponseHandlePolicyRetry` (فضای نام `RestApiCommunication.Model.ResponseHandlePolicies.Retry`):

| ‏Factory | شرط |
| --- | --- |
| `RetryIfEmptyDefaultSettings` | بدنه خالی؛ ۵ تلاش مجدد، با فاصله ۵ ثانیه |
| `RetryIfEmpty(retryCount, delay, httpStatusCodes = null, customActionToRunBeforeRetry = null)` | بدنه خالی یا یکی از کدهای وضعیت |
| `RetryIfCondition(retryCount, delay, customValidator, httpStatusCodes = null, customActionToRunBeforeRetry = null)` | ‏`customValidator(body)` برابر true باشد یا یکی از کدهای وضعیت |

```csharp
using System.Net;
using RestApiCommunication.Model.ResponseHandlePolicies.Retry;

public Task<JobStatus> WaitForJobAsync(string jobId)
{
    using var options = new RestApiTransmitAsyncOptions(GetDataAsync);

    options.ResponseHandlePolicyList.Add(
        RestApiResponseHandlePolicyRetry.RetryIfCondition(
            retryCount: 5,
            delay: TimeSpan.FromSeconds(2),
            customValidator: body => body is not null && body.Contains("\"state\":\"running\""),
            httpStatusCodes: [HttpStatusCode.ServiceUnavailable, HttpStatusCode.TooManyRequests],
            customActionToRunBeforeRetry: force => Console.WriteLine("retrying...")));

    return dummy.SendDummyReceiveAsJsonAsync<JobStatus>($"jobs/{jobId}", options);
}

public sealed class JobStatus
{
    public string State { get; set; }
}
```

تلاش مجدد فقط برای بدنه خالی:

```csharp
using RestApiCommunication.Model.ResponseHandlePolicies.Retry;

options.ResponseHandlePolicyList.Add(
    RestApiResponseHandlePolicyRetry.RetryIfEmpty(retryCount: 3, delay: TimeSpan.FromSeconds(1)));
```

نحوه کار: وقتی شرط برقرار باشد و `RetryCount > 0`، سیاست `CustomActionToRunBeforeRetry` را اجرا می‌کند، به اندازه `DelayBetweenRequests` صبر می‌کند، ‏`RetryCount` را یک واحد کم می‌کند و دوباره می‌فرستد. وقتی سهمیه تلاش مجدد تمام شود و شرط همچنان برقرار باشد، سیاست `RestApiTransmitFailedUnauthorizedException` پرتاب می‌کند (با وجود نامش، سیاست‌های تلاش مجدد و redirect هم وقتی تلاش‌هایشان تمام شود همین را پرتاب می‌کنند) و شمارنده خود را بازمی‌گرداند.

هر factory یک نمونه تازه برمی‌گرداند، چون `RetryCount` در هر فراخوانی کم می‌شود. یک نمونه سیاست تلاش مجدد را بین فراخوانی‌های همزمان به اشتراک نگذارید. سیاستی که در `ResponseHandlePolicyList` ‏wrapper ذخیره شود بین همه فراخوانی‌های آن کلاینت مشترک است، پس سیاست‌های دارای وضعیت را ترجیحاً برای هر فراخوانی اضافه کنید یا سیاست‌های سفارشی را بدون وضعیت بنویسید.

تلاش مجدد به idempotent بودن متد HTTP مشروط نیست؛ درخواست‌های غیر idempotent را فقط وقتی دوباره امتحان کنید که شرط ثابت کند سرور آن‌ها را پردازش نکرده است.

### ‏Redirect

`RestApiClientOptions.AllowAutoRedirect` به‌طور پیش‌فرض `false` است، پس `HttpClient` پاسخ 3xx را برمی‌گرداند و سیاست redirect آن را مدیریت می‌کند.

| سیاست | رفتار هنگام `302 Found` / `307 Temporary Redirect` |
| --- | --- |
| `RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings` | دنبال کردن `Location` (به‌طور پیش‌فرض ۳ بار) — **پیش‌فرض** |
| `RestApiResponseHandlePolicyRedirect.ApplyRedirection(retryCount)` | دنبال کردن `Location` تا `retryCount` بار |
| `RestApiResponseHandlePolicyRedirect.IgnoreAndReturnResponse` | برگرداندن پاسخ 3xx بدون تغییر |
| `RestApiResponseHandlePolicyRedirect.ThrowException` | پرتاب `RestApiTransmitFailedRedirectException` (همگام)؛ مسیر ناهمگام `RestApiTransmitFailedUnauthorizedException` پرتاب می‌کند |

سیاست apply هدر `Location` را می‌خواند، ‏URL درخواست را با مقدار `Location` بدون query string آن جایگزین می‌کند، مقدار `Set-Cookie` را به درخواست بعدی منتقل می‌کند، یک ثانیه صبر می‌کند (`DelayBetweenRequests`) و دوباره می‌فرستد. درخواست متد و بدنه اصلی خود را حفظ می‌کند. وقتی سهمیه redirect تمام شود `RestApiTransmitFailedUnauthorizedException` پرتاب می‌کند. اگر پاسخ هدر `Location` نداشته باشد، ‏URL بدون تغییر می‌ماند.

برای آشکار کردن redirectها به‌جای دنبال کردن آن‌ها، سیاست پیش‌فرض را جایگزین کنید:

```csharp
using RestApiCommunication.Model.ResponseHandlePolicies.Redirect;

using var options = new RestApiTransmitAsyncOptions(GetDataAsync);
options.ResponseHandlePolicyList.RemoveAll(p => p is RestApiResponseHandlePolicyRedirect);
options.ResponseHandlePolicyList.Add(RestApiResponseHandlePolicyRedirect.IgnoreAndReturnResponse);
```

شرط پیش‌فرض `302` و `307` را پوشش می‌دهد. برای واکنش به کدهای redirect دیگر، شرط را تغییر دهید:

```csharp
var redirect = RestApiResponseHandlePolicyRedirect.ApplyRedirection(5);
redirect.Condition.StatusCodes =
[
    HttpStatusCode.MovedPermanently,   // 301
    HttpStatusCode.Redirect,           // 302
    HttpStatusCode.SeeOther,           // 303
    HttpStatusCode.TemporaryRedirect,  // 307
    HttpStatusCode.PermanentRedirect   // 308
];
options.ResponseHandlePolicyList.RemoveAll(p => p is RestApiResponseHandlePolicyRedirect);
options.ResponseHandlePolicyList.Add(redirect);
```

همچنین وقتی `RestApiClientOptions` را خودتان می‌سازید، ‏`AllowAutoRedirect = true` به handler اجازه می‌دهد redirectها را خودکار دنبال کند.

### عدم احراز هویت / تازه‌سازی توکن

`RestApiResponseHandlePolicyUnauthorizedAccess` (فضای نام `RestApiCommunication.Model.ResponseHandlePolicies.UnauthorizedAccess`) به `401 Unauthorized` واکنش نشان می‌دهد:

| سیاست | رفتار |
| --- | --- |
| `GetTokenAndRetryDefaultSettings` | تازه‌سازی توکن و تلاش مجدد، ۵ تلاش، با فاصله ۵ ثانیه — **پیش‌فرض** |
| `GetTokenAndRetry(retryCount, delay)` | همان با محدودیت‌های سفارشی |
| `IgnoreAndReturnResponse` | برگرداندن پاسخ 401 بدون تغییر |
| `ThrowException` | پرتاب `RestApiTransmitFailedUnauthorizedException` |

سیاست get-token-and-retry فقط وقتی عمل می‌کند که احراز هویت درخواست یک احراز هویت توکنی با `RetryIfUnauthorizedAccessPolicyDefined = true` باشد:

- `RestApiCustomNameAccessTokenAuthentication` و زیرکلاس‌های آن (Basic، ‏Bearer، بدون پیشوند، نام سفارشی): ‏`UpdateTokenDelegate(true)` را صدا می‌زند، صبر می‌کند و دوباره می‌فرستد.
- `RestApiAsyncBearerAccessTokenAuthentication` (فقط فراخوانی‌های ناهمگام): ‏`RefreshTokenAsync` را await می‌کند.

اگر این پرچم `false` باشد، یا درخواست از نام کاربری/گذرواژه یا اعتبارنامه شبکه استفاده کند، 401 بدون تغییر عبور می‌کند و سپس توسط بررسی وضعیت و سیاست مدیریت استثنای wrapper مدیریت می‌شود.

401ی که بدنه آن می‌گوید آدرس IP فراخواننده مجاز نیست (مثلاً `IP Address is not allowed`، ‏`IP not whitelisted`، ‏`IP address is not permitted`) دوباره امتحان نمی‌شود، چون توکن جدید نمی‌تواند آن را رفع کند؛ سیاست بلافاصله `RestApiTransmitFailedUnauthorizedException` پرتاب می‌کند. وقتی سهمیه تلاش مجدد تمام شود نیز همین استثنا پرتاب می‌شود.

```csharp
using RestApiCommunication.Model.ResponseHandlePolicies.UnauthorizedAccess;

using var options = new RestApiTransmitAsyncOptions(PostDataAsync);
options.ResponseHandlePolicyList.RemoveAll(p => p is RestApiResponseHandlePolicyUnauthorizedAccess);
options.ResponseHandlePolicyList.Add(RestApiResponseHandlePolicyUnauthorizedAccess.ThrowException);
```

محدودیت‌های سفارشی:

```csharp
options.ResponseHandlePolicyList.RemoveAll(p => p is RestApiResponseHandlePolicyUnauthorizedAccess);
options.ResponseHandlePolicyList.Add(
    RestApiResponseHandlePolicyUnauthorizedAccess.GetTokenAndRetry(retryCount: 2, delay: TimeSpan.FromSeconds(1)));
```

### سیاست‌های سفارشی

```csharp
using RestApiCommunication.Model;
using RestApiCommunication.Model.ResponseHandlePolicies;
using RestApiCommunication.Model.TransmitOptions;

public sealed class RetryOnRateLimitPolicy(int maxRetries, TimeSpan delay) : RestApiBaseResponseHandlePolicy
{
    private int remaining = maxRetries;

    public override RestApiResponseHandleCondition Condition { get; set; } = new()
    {
        StatusCodes = [System.Net.HttpStatusCode.TooManyRequests]
    };

    public override RestApiResponse HandleCondition(
        RestApiResponse response, RestApiRequest request, RestApiTransmitOptions options,
        Func<RestApiTransmitOptions, RestApiResponse> execute)
    {
        if (remaining > 0 && Condition.MeetsCondition(response))
        {
            remaining--;
            Task.Delay(delay).GetAwaiter().GetResult();
            return execute(options);
        }
        return response;
    }

    public override async Task<RestApiResponse> HandleConditionAsync(
        RestApiResponse response, RestApiRequest request, RestApiTransmitAsyncOptions options,
        Func<RestApiTransmitAsyncOptions, Task<RestApiResponse>> execute)
    {
        if (remaining > 0 && Condition.MeetsCondition(response))
        {
            remaining--;
            await Task.Delay(delay, options?.CancellationToken ?? CancellationToken.None);
            return await execute(options);
        }
        return response;
    }
}

// Register it for every call of a client:
public sealed class CatalogClient : RestApiClientAbstractWrapper
{
    public CatalogClient()
    {
        ResponseHandlePolicyList.Add(new RetryOnRateLimitPolicy(3, TimeSpan.FromSeconds(1)));
    }
}
```

سیاستی که به یک الگوی بدنه واکنش نشان می‌دهد:

```csharp
public sealed class RetryWhileQueuedPolicy : RestApiBaseResponseHandlePolicy
{
    public override RestApiResponseHandleCondition Condition { get; set; } = new()
    {
        RegexPatterns = ["\"status\"\\s*:\\s*\"queued\""]
    };

    public override async Task<RestApiResponse> HandleConditionAsync(
        RestApiResponse response, RestApiRequest request, RestApiTransmitAsyncOptions options,
        Func<RestApiTransmitAsyncOptions, Task<RestApiResponse>> execute)
    {
        if (!Condition.MeetsCondition(response))
            return response;

        await Task.Delay(TimeSpan.FromSeconds(2), options?.CancellationToken ?? CancellationToken.None);
        return response;   // observe only; return the queued response
    }
}
```

سیاست‌هایی که به `ResponseHandlePolicyList` ‏wrapper اضافه می‌شوند پس از دو سیاست پیش‌فرض قرار می‌گیرند. چون نمونه سیاست شمارنده‌های خودش را نگه می‌دارد، وقتی سیاست دارای وضعیت است برای هر کلاینت/فراخوانی یک نمونه جدید بسازید. ‏`RestApiBaseResponseHandlePolicy` یک پراپرتی `Order` هم دارد، اما لایه انتقال سیاست‌ها را به ترتیب لیست اجرا می‌کند و بر اساس `Order` مرتب نمی‌کند.

## مدیریت خطا

### کدهای وضعیت

wrapper پاسخی را ناموفق می‌داند که وضعیت آن چیزی غیر از `200 OK`، ‏`201 Created` یا `202 Accepted` باشد. برای پاسخ ناموفق `LogCustomException` و سپس `ExceptionHandlePolicy.HandleResponse` را صدا می‌زند. خود `RestApiClient` برای هر وضعیتی `RestApiResponse` را برمی‌گرداند.

توجه کنید `204 No Content` برای wrapper ناموفق محسوب می‌شود و بدنه خالی آن نیز `RestApiEmptyResponseException` را فعال می‌کند مگر اینکه `ThrowErrorOnEmptyResponse = false` باشد.

### سیاست‌های مدیریت استثنا

`RestApiExceptionHandlePolicy` (فضای نام `RestApiCommunication.Exceptions.ExceptionHandlePolicy`) تعیین می‌کند wrapper چه چیزی برگرداند یا پرتاب کند:

| سیاست | هنگام استثنا | هنگام پاسخ ناموفق |
| --- | --- | --- |
| `IgnoreAndReturnResponse` (پیش‌فرض) | دوباره پرتاب می‌کند | بدنه پاسخ را برمی‌گرداند |
| `new RestApiExceptionHandlePolicyIgnoreAndReturnResponse([status codes])` | دوباره پرتاب می‌کند | برای کدهای فهرست‌شده `RestApiTransmitFailedException` پرتاب می‌کند، در غیر این صورت بدنه را برمی‌گرداند |
| `ReturnNull` | ‏`null` برمی‌گرداند | ‏`null` برمی‌گرداند |
| `ThrowException` | دوباره پرتاب می‌کند | ‏`RestApiTransmitFailedException` یا برای SOAP fault ‏`RestApiSoapFaultException` پرتاب می‌کند |

```csharp
using System.Net;
using RestApiCommunication.Exceptions;
using RestApiCommunication.Exceptions.ExceptionHandlePolicy;

using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
{
    // Return bodies for most failures, but throw on 404 and 409.
    ExceptionHandlePolicy = new RestApiExceptionHandlePolicyIgnoreAndReturnResponse(
        [HttpStatusCode.NotFound, HttpStatusCode.Conflict])
};

var request = new CreateOrderRequest { Sku = "ABC-1", Quantity = 2 };

try
{
    var order = await request.SendObjectAsJsonAsync<CreateOrderRequest, Order>("orders", options);
}
catch (RestApiTransmitFailedException ex)
{
    Console.WriteLine($"{(int)ex.StatusCode} {ex.StatusCode} from {ex.Target}");
    Console.WriteLine(ex.Content);
}
```

با سیاست پیش‌فرض، بدنه یک پاسخ ناموفق (مثلاً یک سند خطای JSON) به متد کمکی برگردانده و به `TOutput` دیسریالایز می‌شود. اگر بدنه خطا شکل دیگری داشته باشد، نتیجه ممکن است شیئی با مقادیر پیش‌فرض باشد، یا اگر بدنه اصلاً JSON نباشد `default`. وقتی فراخواننده‌ها نباید بدنه خطا را با نتیجه موفق اشتباه بگیرند از `ThrowException` استفاده کنید.

استثناهایی که از `RestApiException` مشتق می‌شوند (timeoutها، پاسخ‌های خالی، شکست ارسال، خطاهای (دی)سریالایزیشن) صرف‌نظر از سیاست مدیریت استثنا از wrapper عبور می‌کنند.

### استثناها

| استثنا | چه زمانی پرتاب می‌شود | اعضای مفید |
| --- | --- | --- |
| `RestApiException` | کلاس پایه استثناهای کتابخانه | |
| `RestApiTransmitFailedException` | پاسخ ناموفق و سیاستی که استثنا پرتاب می‌کند | `StatusCode`، ‏`Content`، ‏`Target` |
| `RestApiTransmitFailedUnauthorizedException` | سیاست 401 استثنا پرتاب کند، یا سهمیه تلاش مجدد/redirect تمام شود | `Content` |
| `RestApiTransmitFailedRedirectException` | سیاست پرتاب استثنای redirect (همگام) | `Content` |
| `RestApiEmptyResponseException` | بدنه خالی با `ThrowErrorOnEmptyResponse = true` | `RawRequest` |
| `RestApiSerializationException<T>` | سریالایزیشن درخواست شکست بخورد | |
| `RestApiDeserializationException<T>` | دیسریالایزیشن پاسخ شکست بخورد | `Content` |
| `RestApiSoapFaultException` | ‏SOAP fault در پاسخ | `FaultCode`، ‏`SubCode`، ‏`Reason`، ‏`FaultActor`، ‏`AdditionalDetails` |
| `RestApiTimeoutException` | مهلت زمانی تمام شود | `CallerCancelled` |
| `RestApiSemaphoreOverflowTimeoutException` | ‏timeout هنگام انتظار برای ظرفیت | |
| `RestApiCancelledBeforeTransmitException` | توکن فراخواننده پیش از ارسال لغو شده باشد | |

پیام `RestApiTransmitFailedException` شامل وضعیت، مقصد و یک قطعه تک‌خطی و ماسک‌شده از بدنه (تا ۵۱۲ کاراکتر) است؛ `Content` کل بدنه را نگه می‌دارد.

از خاص‌ترین به عام‌ترین catch کنید:

```csharp
using RestApiCommunication.Exceptions;

var client = new OrdersClient("https://api.example.com/v1", "token");

try
{
    var order = await client.GetOrderAsync("42");
}
catch (RestApiCancelledBeforeTransmitException)
{
    // nothing was sent
}
catch (RestApiTimeoutException ex)
{
    Console.WriteLine($"Timed out; caller cancelled: {ex.CallerCancelled}");
}
catch (RestApiTransmitFailedUnauthorizedException ex)
{
    Console.WriteLine("Unauthorized or retry budget exhausted: " + ex.Content);
}
catch (RestApiTransmitFailedException ex)
{
    Console.WriteLine($"{(int)ex.StatusCode}: {ex.Content}");
}
catch (RestApiDeserializationException<Order> ex)
{
    Console.WriteLine("Unreadable response: " + ex.Content);
}
catch (RestApiException ex)
{
    Console.WriteLine(ex.Message);
}
```

### `ReportedStatusResolver`

بعضی APIها `200 OK` پاسخ می‌دهند و خطا را در بدنه قرار می‌دهند. ‏`ReportedStatusResolver` به فراخوانی اجازه می‌دهد وضعیت متفاوتی را به message inspector (نقطه اتصال لاگ) گزارش کند بدون اینکه خود پاسخ تغییر کند:

```csharp
using System.Net;

using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
{
    ReportedStatusResolver = (body, statusSent) =>
        statusSent == HttpStatusCode.OK && body is not null && body.Contains("\"status\":\"error\"")
            ? HttpStatusCode.BadRequest
            : statusSent
};
```

resolver مقدار `(body, statusTheServerSent)` را دریافت و وضعیت گزارش‌شدنی را برمی‌گرداند. اگر استثنا پرتاب کند، وضعیت واقعی گزارش می‌شود. لاگ فایل همچنان خط وضعیتی را نشان می‌دهد که از سیم آمده است.

## timeout و لغو

```csharp
using var cts = new CancellationTokenSource();
using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
{
    CancellationContext = CancellationContext.CreateMergedCancellationContext(cts.Token, TimeSpan.FromSeconds(20))
};
```

- `CancellationContext.FromTimeout(timeout)` — فقط مهلت زمانی.
- `new CancellationContext(token, timeout)` — توکن فراخواننده پیوندخورده با یک مهلت اختیاری.
- `CancellationContext.CreateMergedCancellationContext(callerToken, timeout)` — ترکیب درست را انتخاب می‌کند.
- متدهای همگام wrapper ‏context را از آرگومان `TimeSpan timeout` خود تنظیم می‌کنند.
- بدون هیچ timeout، لایه انتقال از ۱۸۰ ثانیه استفاده می‌کند.

وقتی مهلت تمام شود `RestApiTimeoutException` پرتاب می‌شود. اگر توکن فراخواننده هنگام رسیدن یک فراخوانی ناهمگام به لایه انتقال از قبل لغو شده باشد، ‏`RestApiCancelledBeforeTransmitException` پرتاب می‌شود و هیچ درخواستی ارسال نمی‌شود. اگر فراخواننده هنگام در جریان بودن درخواست لغو کند، استثنای timeout دارای `CallerCancelled = true` است.

برای لاگ‌گیری، فراخوانی که پیش از هر پاسخی شکست خورده برای timeoutها `408` و برای خطاهای اتصال (رد شدن، ‏DNS، ‏TLS) ‏`502` را به message inspector گزارش می‌کند.

## جریان تصمیم‌گیری

```text
response received
   │
   ▼
response-handle policies (in list order)
   ├─ 401 + token auth opted in ─► refresh token, wait, re-send (or throw when exhausted / IP refused)
   ├─ 302/307 ─► follow Location, wait 1 s, re-send (or return / throw, depending on policy)
   └─ retry condition matches ─► wait, re-send (or throw when exhausted)
   │
   ▼
empty body? ── yes & ThrowErrorOnEmptyResponse ──► RestApiEmptyResponseException
   │
   ▼
wrapper: status in {200, 201, 202}?
   ├─ yes ─► return body ─► deserialize
   └─ no  ─► LogCustomException ─► ExceptionHandlePolicy.HandleResponse
                 ├─ IgnoreAndReturnResponse ─► return body (or throw for listed codes)
                 ├─ ReturnNull ─► null
                 └─ ThrowException ─► RestApiTransmitFailedException / RestApiSoapFaultException
```

## بهترین روش‌ها

- تازه‌سازی هنگام 401 را صریحاً با `RetryIfUnauthorizedAccessPolicyDefined = true` فعال کنید و کاری کنید delegate توکن، توکن‌های تازه‌شده را cache کند.
- سیاست‌های تلاش مجدد را برای هر فراخوانی بسازید؛ هرگز یک سیاست دارای وضعیت را بین فراخوانی‌های همزمان به اشتراک نگذارید.
- برای فرمان‌ها (ایجاد، پرداخت، لغو) ‏`ThrowException` را انتخاب کنید و برای queryهایی که بدنه خطایشان را بررسی می‌کنید پیش‌فرض را در نظر بگیرید.
- برای فراخوانی‌های ناهمگام همیشه timeout بدهید؛ مقدار پیش‌فرض ۱۸۰ ثانیه به‌ندرت همان چیزی است که می‌خواهید.
- `RestApiCancelledBeforeTransmitException` را «ارسال نشده» و سایر timeoutها را «نتیجه نامعلوم» در نظر بگیرید.

همچنین ببینید: [معماری](architecture.md) · [سریالایزیشن](serialization.md) ·
[لاگ‌گیری و ماسک کردن](logging-and-masking.md)
