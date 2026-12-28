**زبان / Language:** فارسی | [English](../architecture.md) · [بازگشت به README](../../README.fa.md)

# معماری

این راهنما توضیح می‌دهد RestApiCommunication چگونه ساخته شده است: لایه‌هایی که یک فراخوانی از آن‌ها عبور می‌کند، مسئولیت هر لایه، نحوه نگهداری نمونه‌های `HttpClient` در pool و نقاط توسعه‌ای که وجود دارد.

## فهرست

- [لایه‌ها](#لایهها)
- [چرخه عمر یک فراخوانی نوع‌دار](#چرخه-عمر-یک-فراخوانی-نوع‌دار)
- [API سطح بالا: `RestApiClientAbstractWrapper`](#api-سطح-بالا-restapiclientabstractwrapper)
  - [اعضا](#اعضا)
  - [متدهای ارسال](#متدهای-ارسال)
  - [resolve کردن URL](#resolve-کردن-url)
  - [execution context: ‏`RestApiClientAbstractWrapper<TContext>`](#execution-context-restapiclientabstractwrappertcontext)
- [گزینه‌های ارسال و delegateها](#گزینههای-ارسال-و-delegateها)
- [API سطح پایین: `RestApiClient`](#api-سطح-پایین-restapiclient)
  - [`RestApiClientOptions`](#restapiclientoptions)
  - [pool مربوط به `HttpClient`](#pool-مربوط-به-httpclient)
  - [timeout، لغو و watchdog](#timeout-لغو-و-watchdog)
- [مدل‌های درخواست و پاسخ](#مدلهای-درخواست-و-پاسخ)
- [مسیریابی از طریق پراکسی رله](#مسیریابی-از-طریق-پراکسی-رله)
- [scopeهای مشاهده](#scopeهای-مشاهده)
- [نقاط توسعه](#نقاط-توسعه)
- [نکات طراحی و دام‌ها](#نکات-طراحی-و-دامها)

## لایه‌ها

```text
Application client (derives from RestApiClientAbstractWrapper)
        │  typed helpers: SendObjectAsJsonAsync, SendObjectAsXmlAsync, ...
        ▼
TransmitExtensions ── serialize request ──► wrapper.PostDataAsync / GetDataAsync / ...
        │                                          │ builds RestApiClientOptions + RestApiRequest
        │                                          ▼
        │                                   RestApiClient.ExecuteAsync
        │                                          │ IHttpMessageInspector (request log)
        │                                          │ HttpClient (pooled by RestApiHttpClientFactory)
        │                                          │ IHttpMessageInspector (response log)
        │                                          │ response-handle policies (retry / redirect / 401)
        │                                          ▼
        │                                   RestApiResponse
        │                                          │ wrapper.HandleResponse (ExceptionHandlePolicy)
        ▼                                          ▼
TransmitExtensions ◄── deserialize response ── raw response string
```

هر لایه یک وظیفه دارد:

| لایه | مسئولیت | کاری که انجام *نمی‌دهد* |
| --- | --- | --- |
| متدهای کمکی ارسال | انتخاب سریالایزر/نوع محتوا، سریالایز، دیسریالایز | ارسال بایت‌ها، تصمیم درباره معنای وضعیت |
| wrapper | آدرس پایه، هدرهای پیش‌فرض، احراز هویت، گزینه‌های کلاینت، بررسی وضعیت، سیاست مدیریت استثنا | parse کردن بدنه‌ها |
| `RestApiClient` | ساخت پیام HTTP، ارسال، لاگ، اعمال سیاست‌های مدیریت پاسخ، بررسی بدنه خالی | تفسیر خطاهای سطح برنامه |
| `RestApiHttpClientFactory` | نگهداری نمونه‌های `HttpClient`/handler در pool بر اساس تنظیمات انتقال | ‏timeout هر درخواست (بر عهده helper است) |
| `IHttpMessageInspector` | دریافت لاگ‌های قالب‌بندی‌شده؛ در صورت نیاز stub کردن لایه انتقال | قالب‌بندی لاگ‌ها (کار کتابخانه است) |

## چرخه عمر یک فراخوانی نوع‌دار

1. **متد کمکی گزینه‌ها را clone می‌کند.** ‏`SendObjectAsJsonAsync` (و سایر متدهای کمکی قالب) گزینه‌های ارسال را clone می‌کند و `Serializer`، ‏`Deserializer`، ‏`RequestContentType` و `ResponseContentType` را برای آن قالب تنظیم می‌کند.
2. **سریالایزیشن.** ‏`RestApiSerializeHelper.Serialize` ابتدا `CustomActionBeforeSerialization` و سپس سریالایزر انتخاب‌شده توسط `Serializer` را اجرا می‌کند. شکست آن `RestApiSerializationException<T>` پرتاب می‌کند مگر اینکه `ThrowErrorOnSerializationError` برابر `false` باشد.
3. **delegate ارسال.** متن سریالایزشده به `TransmitAsync` (یا `Transmit` همراه timeout) داده می‌شود که همان متد ارسال wrapper است که هنگام ساخت گزینه‌ها داده‌اید. اگر آن متد متعلق به یک `RestApiClientAbstractWrapper<TContext>` باشد، فراخوانی داخل execution context آن اجرا می‌شود.
4. **wrapper فراخوانی را آماده می‌کند.** در فراخوانی‌های ناهمگام، توکنی که از قبل لغو شده باشد پیش از ساخته شدن هر چیزی `RestApiCancelledBeforeTransmitException` پرتاب می‌کند. ‏URL با `AbsoluteUrl` resolve می‌شود. ‏`GetClientParameters` شیء `RestApiRequest` ‏(URL، محتوا، نوع محتوا، نوع Accept، ‏encoding، احراز هویت، هدرها) و `RestApiClientOptions` ‏(decompression، ‏TLS، اعتبارسنجی گواهی، سوئیچ‌های ماسک، پراکسی، کلید pool) را می‌سازد.
5. **انتقال.** ‏`RestApiClient` درخواست را به `HttpRequestMessage` تبدیل می‌کند، در صورت پیکربندی پراکسی رله را اعمال می‌کند، لاگ درخواست را به inspector می‌نویسد، از طریق `HttpClient` موجود در pool ارسال می‌کند، بدنه را یک بار decode می‌کند و لاگ پاسخ را می‌نویسد.
6. **سیاست‌های مدیریت پاسخ.** هر سیاست در `ResponseHandlePolicyList` به ترتیب لیست پاسخ را می‌بیند و ممکن است درخواست را دوباره بفرستد (تلاش مجدد، ‏redirect، تازه‌سازی توکن).
7. **بررسی بدنه خالی و hookها.** بدنه خالی وقتی `ThrowErrorOnEmptyResponse` برابر `true` باشد `RestApiEmptyResponseException` پرتاب می‌کند. سپس `CustomValidatorBeforeDeserialization` و `CustomActionBeforeDeserialization` اجرا می‌شوند.
8. **بررسی وضعیت در wrapper.** ‏`HandleResponse` هر وضعیتی غیر از `200`، ‏`201` یا `202` را ناموفق می‌داند، ‏`LogCustomException` را صدا می‌زند و از `ExceptionHandlePolicy` می‌پرسد چه کند. متن خام بدنه برگردانده می‌شود.
9. **دیسریالایزیشن.** ‏`RestApiSerializeHelper.Deserialize<TOutput>` متن را parse می‌کند. شکست آن `RestApiDeserializationException<T>` پرتاب می‌کند مگر اینکه `ThrowErrorOnDeserializationError` برابر `false` باشد.

استثناهایی که `RestApiException` نیستند و از لایه انتقال بیرون می‌زنند به `LogException` و سپس به `ExceptionHandlePolicy.HandleException` داده می‌شوند.

## API سطح بالا: `RestApiClientAbstractWrapper`

`RestApiClientAbstractWrapper` کلاس پایه‌ای است که کلاینت‌های برنامه از آن مشتق می‌شوند. این کلاس تنظیمات هر سرویس و متدهای ارسال protected را در اختیار دارد.

### اعضا

| عضو | دسترسی | پیش‌فرض | توضیحات |
| --- | --- | --- | --- |
| `__SetEndPoint(string)` | protected | — | آدرس پایه مورد استفاده `AbsoluteUrl` را تنظیم می‌کند |
| `AbsoluteUrl(string urlChunk, params string[] args)` | public virtual | — | ‏URLهای مطلق را بدون تغییر برمی‌گرداند؛ نسبی‌ها را به آدرس پایه می‌چسباند؛ فقط وقتی آرگومان داده شود با `args` فرمت می‌کند |
| `CustomRequestHeaders` | protected | خالی | هدرهایی که به هر درخواست این کلاینت اضافه می‌شوند |
| `Authentication` | protected | `null` | احراز هویتی که وقتی گزینه‌های ارسال احراز هویت خود را ندارند استفاده می‌شود |
| `Encoding` | protected | ‏UTF-8 | ‏encoding بدنه درخواست |
| `ResponseHandlePolicyList` | public | خالی | سیاست‌هایی که به هر شیء گزینه‌های ارسال ساخته‌شده برای این کلاینت افزوده می‌شوند |
| `MessageInspector` | public virtual | `RestApiDummyMessageInspector` | نقطه اتصال لاگ/بازرسی |
| `ProxyUrl` | public | `null` | آدرس پراکسی رله ([مسیریابی از طریق پراکسی رله](#مسیریابی-از-طریق-پراکسی-رله) را ببینید) |
| `CustomUniqueKey` | public | `null` | بخشی از کلید `HttpClient` در pool |
| `IgnoreSslCertificateValidation` | public | `false` | دور زدن اعتبارسنجی TLS برای هر کلاینت |
| `SkipBodyMasking` | protected | `false` | انصراف هر کلاینت از ماسک بدنه در لاگ |
| `LogResponseBodyOnlyOnFailure` | protected | `false` | حذف بدنه پاسخ‌های موفق از لاگ |
| `LogException` | public virtual | بدون عملیات | برای استثناهای غیرکتابخانه‌ای که از لایه انتقال بیرون می‌زنند فراخوانی می‌شود |
| `LogCustomException` | public virtual | بدون عملیات | برای پاسخ‌هایی که وضعیتشان 200/201/202 نیست فراخوانی می‌شود |
| `Initialize()` | protected virtual | بدون عملیات | ‏hook برای کلاس‌های مشتق |
| `dummy` | protected static | `DummySerializable` | شیء درخواست خالی مشترک |

### متدهای ارسال

| متد | فعل | رفتار محتوا |
| --- | --- | --- |
| `GetData(content, url, timeout, options)` / `GetDataAsync(content, url, options)` | GET | به‌عنوان query string اضافه می‌شود |
| `PostData` / `PostDataAsync` | POST | بدنه |
| `PutData` / `PutDataAsync` | PUT | بدنه |
| `PatchData` / `PatchDataAsync` | PATCH | بدنه |
| `DeleteData` / `DeleteDataAsync` | DELETE | به‌عنوان query string اضافه می‌شود |
| `DeleteDataWithBodyAsync(content, url, options)` | DELETE | بدنه (فقط ناهمگام) |
| `PostMultipart`، ‏`PutMultipart`، ‏`PatchMultipart` ‏(+ `Async`) | POST، ‏PUT، ‏PATCH | یک `HttpContent` که همان‌طور ارسال می‌شود |

متدهای ارسال همگام یک `TimeSpan timeout` می‌گیرند و آن را در `CancellationContext` گزینه‌ها ذخیره می‌کنند. متدهای ارسال ناهمگام از `CancellationContext` موجود در گزینه‌ها استفاده می‌کنند.

```csharp
using System;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RestApiCommunication.Client;
using RestApiCommunication.Model.TransmitOptions;
using RestApiCommunication.Serializing;

public sealed class FilesClient : RestApiClientAbstractWrapper
{
    static FilesClient() => RestApiJsonSettings.Use(new JsonSerializerSettings());

    public FilesClient(string baseUrl) => __SetEndPoint(baseUrl);

    public Task<string> UploadAsync(HttpContent content) =>
        PostMultipartAsync(content, "files", new RestApiTransmitAsyncOptions(PostDataAsync));

    public Task<string> DeleteWithBodyAsync(string json) =>
        DeleteDataWithBodyAsync(json, "files", new RestApiTransmitAsyncOptions(DeleteDataWithBodyAsync));

    public string GetSync(string id) =>
        GetData(null, $"files/{id}", TimeSpan.FromSeconds(10), new RestApiTransmitOptions(GetData));
}
```

### resolve کردن URL

`AbsoluteUrl` فاصله‌های اضافی را حذف می‌کند و سپس:

- اگر قطعه خالی باشد آدرس پایه را برمی‌گرداند؛
- اگر قطعه با `http` شروع شود (مقایسه ordinal و بدون حساسیت به بزرگی/کوچکی حروف) آن را بدون تغییر برمی‌گرداند؛
- در غیر این صورت آدرس پایه و قطعه را با دقیقاً یک `/` به هم می‌چسباند.

`string.Format` فقط وقتی آرگومان فرمت داده شود اعمال می‌شود، بنابراین URLهایی که `{` یا `}` دارند (مثلاً JSON در query string) مشکلی ایجاد نمی‌کنند.

```csharp
// inside a wrapper whose base URL is "https://api.example.com/v1/"
AbsoluteUrl("orders");                      // https://api.example.com/v1/orders
AbsoluteUrl("https://other.example.com/x"); // https://other.example.com/x
AbsoluteUrl("orders/{0}", "42");            // https://api.example.com/v1/orders/42
```

### execution context: ‏`RestApiClientAbstractWrapper<TContext>`

`RestApiClientAbstractWrapper<TContext>` یک `ExecutionContext` ‏(`RestApiInterceptionContext<TContext>`) اضافه می‌کند و `IExecutionContextAccessor` را پیاده‌سازی می‌کند. وقتی delegate ارسال متعلق به چنین wrapperی باشد، ارسال داخل آن context اجرا می‌شود: ‏factory یک `TContext` می‌سازد، ‏`BeforeInterception` اجرا می‌شود، ارسال انجام می‌شود، ‏`AfterInterception` اجرا می‌شود و context ‏dispose می‌شود. اگر `DisposableContextFactory` برابر `null` باشد، ارسال مستقیماً اجرا می‌شود.

```csharp
using System;
using RestApiCommunication.Client;

public sealed class ScopedClient : RestApiClientAbstractWrapper<MyScope>
{
    public ScopedClient()
    {
        ExecutionContext = new RestApiInterceptionContext<MyScope>
        {
            DisposableContextFactory = () => new MyScope(),
            BeforeInterception = scope => scope.Start(),
            AfterInterception = scope => scope.Stop()
        };
    }
}

public sealed class MyScope : IDisposable
{
    public void Start() { }
    public void Stop() { }
    public void Dispose() { }
}
```

از این قابلیت برای وضعیت محیطی که باید هر فراخوانی یک کلاینت را در بر بگیرد استفاده کنید، مانند scope همبستگی (correlation)، واحد کار (unit of work) یا اندازه‌گیری زمان. ‏`IExecutionContext` و `IExecutionContextAccessor` در `RestApiCommunication.Interfaces` قرار دارند.

## گزینه‌های ارسال و delegateها

گزینه‌های ارسال حلقه اتصال بین یک متد کمکی و یک متد ارسال هستند:

- `RestApiTransmitOptions(RestApiTransmitDelegate transmit, RestApiClientAbstractWrapper abstractWrapper = null)`
- `RestApiTransmitAsyncOptions(RestApiTransmitDelegateAsync transmitAsync, RestApiClientAbstractWrapper abstractWrapper = null)`

وقتی `abstractWrapper` داده نشود، گزینه‌ها wrapper مالک را از `Target` ‏delegate بازیابی می‌کنند؛ به همین دلیل `new RestApiTransmitAsyncOptions(PostDataAsync)` مقدار `ResponseHandlePolicyList` کلاینت را دریافت می‌کند. اگر به‌جای متد نمونه یک lambda بدهید، ‏wrapper قابل بازیابی نیست و سیاست‌های آن افزوده نمی‌شوند.

انواع delegate (فضای نام `RestApiCommunication.Model.Delegates`):

| ‏Delegate | امضا |
| --- | --- |
| `RestApiTransmitDelegate` | `string (string requestContent, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)` |
| `RestApiTransmitDelegateAsync` | `Task<string> (string requestContent, string url, RestApiTransmitAsyncOptions transmitOptions)` |
| `RestApiTransmitDelegate<TInput, TOutput>` | امضای متد کمکی نوع‌دار که `ReceiveAsWrappedTypedResponse` استفاده می‌کند |
| `RestApiTransmitDelegateAsync<TInput, TOutput>` | امضای متد کمکی نوع‌دار که `ReceiveAsWrappedTypedResponseAsync` استفاده می‌کند |

## API سطح پایین: `RestApiClient`

```text
public class RestApiClient : IDisposable
{
    public RestApiClient(RestApiClientOptions options, IHttpMessageInspector messageInspector);
    public RestApiClientOptions Options { get; }
    public RestApiResponse Execute(RestApiRequest request, RestApiTransmitOptions? transmitOptions, RestApiMethod method);
    public Task<RestApiResponse> ExecuteAsync(RestApiRequest request, RestApiTransmitAsyncOptions? transmitOptions, RestApiMethod method);
}
```

متدهای extension در `RestApiClientExtensions` متد `Execute`/`ExecuteAsync` را با یک `RestApiMethod` ثابت صدا می‌زنند: ‏`Get`، ‏`Post`، ‏`Put`، ‏`Patch`، ‏`Delete`، ‏`Head`، ‏`Options`، ‏`Trace`، ‏`Copy`، ‏`Merge`، ‏`Search` و نسخه‌های `Async` آن‌ها.

داخل `Execute`/`ExecuteAsync`:

1. `CustomActionAfterSerialization` و `CustomValidatorAfterSerialization` روی درخواست اجرا می‌شوند.
2. درخواست به `HttpRequestMessage` تبدیل می‌شود. هدرهای احراز هویت اضافه می‌شوند (در مسیر ناهمگام به‌صورت ناهمگام، که استفاده از `RestApiAsyncBearerAccessTokenAuthentication` را ممکن می‌کند).
3. لاگ درخواست از طریق `BeforeSendRequest`/`BeforeSendRequestAsync` نوشته می‌شود.
4. درخواست ارسال می‌شود — اگر `CustomTransmitDelegate`/`CustomTransmitDelegateAsync` تنظیم شده باشد از طریق آن، در غیر این صورت از طریق `HttpClient` موجود در pool.
5. بدنه یک بار decode می‌شود (مگر اینکه `CompletionOption` برابر `ResponseHeadersRead` باشد) و بین لاگ و `RestApiResponse` برگشتی مشترک است.
6. لاگ پاسخ از طریق `AfterReceiveReply`/`AfterReceiveReplyAsync` نوشته می‌شود؛ وضعیت ممکن است توسط `ReportedStatusResolver` بازطبقه‌بندی شده باشد.
7. سیاست‌های مدیریت پاسخ اجرا می‌شوند.
8. بررسی بدنه خالی اجرا می‌شود.
9. اگر چیزی استثنا پرتاب کند، یک لاگ `Exception :: ...` به inspector نوشته و استثنا دوباره پرتاب می‌شود.

### `RestApiClientOptions`

`RestApiClientOptions` از گزینه‌های ارسال ساخته می‌شود و handler را کنترل می‌کند:

| پراپرتی | پیش‌فرض | توضیحات |
| --- | --- | --- |
| `AutomaticDecompression` | `None` ‏(wrapper مقدار `GZip \| Deflate` را تنظیم می‌کند) | ‏decompression پاسخ |
| `SslProtocols` | `None` (پیش‌فرض سیستم) | نسخه‌های TLS |
| `IgnoreSslCertificateValidation` | `false` | پذیرش هر گواهی سرور |
| `AllowAutoRedirect` | `false` | اجازه دنبال کردن redirect توسط خود `HttpClient` |
| `Encoding` | `null` | ‏encoding درخواست |
| `SkipBodyMasking` | `false` | انصراف از ماسک برای هر فراخوانی |
| `ProxyUrl` | خالی | آدرس پراکسی رله |
| `CustomUniqueKey` | خالی | جزء کلید pool |
| `TimeOut`، ‏`CancellationToken` | از گزینه‌های ارسال | مهلت و لغو |
| `ResponseHandlePolicyList` | `null` | توسط لایه انتقال استفاده نمی‌شود؛ سیاست‌ها از گزینه‌های ارسال خوانده می‌شوند |

### pool مربوط به `HttpClient`

نمونه‌های `HttpClient` توسط `RestApiHttpClientFactory.CreateClient` در pool نگهداری می‌شوند. کلید pool شامل هر گزینه‌ای است که handler را شکل می‌دهد (decompression، ‏TLS، اعتبارسنجی گواهی، ‏redirect و هویت اعتبارنامه شبکه) به‌علاوه `CustomUniqueKey`، بنابراین کلاینت‌هایی با تنظیمات انتقال متفاوت هرگز یک handler را به اشتراک نمی‌گذارند. کلاینت‌های pool شده `Timeout = Timeout.InfiniteTimeSpan` دارند؛ مهلت‌ها برای هر درخواست اعمال می‌شوند.

چون handlerها طولانی‌عمر هستند، تغییرات DNS تنها با استفاده مجدد از اتصال دیده نمی‌شوند. برای جدا کردن سرویسی که به handler مخصوص خود نیاز دارد از `CustomUniqueKey` استفاده کنید.

### timeout، لغو و watchdog

`RestApiClientHelper.SendWithTimeoutAndCancellationAsync` مهلت را اعمال می‌کند:

- مهلت مؤثر، ‏timeout گزینه‌های ارسال است، در غیر این صورت timeout گزینه‌های کلاینت، و در غیر این صورت **۱۸۰ ثانیه**.
- یک منبع لغو پیوندخورده، توکن فراخواننده و timeout را ترکیب می‌کند.
- یک semaphore همزمانی (۴۰۰۰ مجوز) سقفی در برابر صف بی‌حد است؛ انتظار طولانی‌تر از timeout باعث `RestApiSemaphoreOverflowTimeoutException` می‌شود.
- یک watchdog با ارسال مسابقه می‌دهد. وقتی مهلت برنده شود، خطا به `RestApiTimeoutException` تبدیل می‌شود؛ اگر توکن فراخواننده مدت قابل توجهی پیش از مهلت لغو شده باشد، ‏`CallerCancelled` برابر `true` است.

## مدل‌های درخواست و پاسخ

`RestApiRequest` (مشتق از `RestApiMessage`):

| پراپرتی | پیش‌فرض | توضیحات |
| --- | --- | --- |
| `Url` | `null` | ‏URL مطلق (یا نسبی وقتی پراکسی پیکربندی شده باشد) |
| `Method` | `Get` | ‏`RestApiMethod`؛ متدهای execute آن را با آرگومان متد بازنویسی می‌کنند |
| `ContentType` | `None` | ‏`RestApiContentType` بدنه |
| `AcceptContentType` | `Any` ‏(`*/*`) | هدر `Accept` |
| `Content` | `null` | متن بدنه؛ برای GET، ‏DELETE و HEAD به‌عنوان query string اضافه می‌شود |
| `CustomHttpContent` | `null` | ‏`HttpContent` دلخواه که همان‌طور ارسال می‌شود |
| `Headers` | خالی | `RestApiHeaderCollection` |
| `Cookies` | خالی | ‏`List<RestApiCookie>` که به‌صورت هدر `Cookie` ارسال می‌شود |
| `Authentication` | `null` | `RestApiAuthentication` |
| `Encoding` | `null` | ‏encoding بدنه |
| `OnBeforeRequest`، ‏`OnAfterResponse` | `null` | ‏callback روی `HttpRequestMessage` / `HttpResponseMessage` خام |

`RestApiResponse` (مشتق از `RestApiMessage`): ‏`StatusCode`، ‏`IsSuccessStatusCode`، ‏`Content`، ‏`ContentLength`، ‏`Encoding`، ‏`Headers` (هدرهای پاسخ و محتوا) و `RequestTarget` (متد، ‏scheme، ‏host و مسیر درخواست، بدون query string).

هدر `Content-Type` که در `Headers` قرار گیرد بر `ContentType` درخواست غلبه می‌کند. هدرهایی با نام یا مقدار خالی نادیده گرفته می‌شوند.

کمک‌کننده‌های هدر: ‏`AddHeader`، ‏`AddOrUpdateHeader`، ‏`AddHeaders`، ‏`AddOrUpdateHeaders`. کلاس‌های هدر نوع‌دار: ‏`RestApiHeaderContentType`، ‏`RestApiHeaderUserAgent`، ‏`RestApiHeaderSoapAction`، ‏`RestApiHeaderXAuthToken`، ‏`RestApiHeaderAcceptEncoding` ‏(`Default` = `gzip, deflate`).

`RestApiCookie` دارای `Name`، ‏`Value`، ‏`Path`، ‏`Domain`، ‏`Expires`، ‏`HttpOnly`، ‏`Secure` و موارد دیگر است، به‌علاوه `Parse(setCookieHeader)` که سیاست redirect از آن استفاده می‌کند.

## مسیریابی از طریق پراکسی رله

وقتی `RestApiClientOptions.ProxyUrl` تنظیم شده باشد (از `ProxyUrl` ‏wrapper):

1. URL واقعی درخواست (شامل query string) به‌صورت URL-encoded درمی‌آید.
2. اگر مقدار encode شده حداکثر ۲۰۰ کاراکتر باشد، در هدری با نام `RestApiProxyHeaderOptions.Prefix` (پیش‌فرض `x-proxy`) ارسال می‌شود.
3. در غیر این صورت به تکه‌های ۲۰۰ کاراکتری تقسیم و به‌صورت `{prefix}-segments-0`، ‏`{prefix}-segments-1`، ... ارسال می‌شود.
4. `RequestUri` با `ProxyUrl` جایگزین می‌شود.

پراکسی رله هدر را می‌خواند، مقصد را decode و درخواست را forward می‌کند. هدرهایی که با این پیشوند شروع می‌شوند از لاگ درخواست حذف می‌شوند و URL ثبت‌شده همان مقصد اصلی با پیشوند `~ ` است.

## scopeهای مشاهده

- `RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true)` — عملیاتی را علامت می‌زند که در آن بدنه پاسخی که اصلاً قالب مورد انتظار نیست (مثلاً صفحه خطای HTML یک پراکسی) باید به‌جای برگرداندن `default` باعث `RestApiDeserializationException<T>` شود. این scope مقادیر `AnyTransmitted` و `AnyUnparseableResponse` را ثبت می‌کند. ‏scopeها همراه execution context ناهمگام جریان می‌یابند و تودرتو می‌شوند؛ ‏dispose کردن، ‏scope قبلی را بازمی‌گرداند.

```csharp
using RestApiCommunication.Client;

using (var scope = RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true))
{
    // calls made here treat an unparseable body as a failure
    if (scope.AnyUnparseableResponse)
        Console.WriteLine("At least one response was not in the expected format.");
}
```

- `RestApiCallTimingScope.Begin()` — زمان ارسال و نوشتن لاگ فراخوانی‌های داخل scope را جمع‌آوری می‌کند (`CallCount`، ‏`SendSummary`، ‏`LogWriteSummary`).

```csharp
using RestApiCommunication.Client;

using (var timing = RestApiCallTimingScope.Begin())
{
    // ... make calls ...
    Console.WriteLine($"{timing.CallCount} calls; send {timing.SendSummary}; log {timing.LogWriteSummary}");
}
```

## نقاط توسعه

| نقطه توسعه | محل | کاربرد |
| --- | --- | --- |
| `MessageInspector` | wrapper | لاگ‌گیری، متریک، ‏stub کردن لایه انتقال در تست‌ها |
| `ResponseHandlePolicyList` | ‏wrapper و گزینه‌های ارسال | تلاش مجدد، ‏redirect، ‏401 و سیاست‌های سفارشی |
| `ExceptionHandlePolicy` | گزینه‌های ارسال | تعیین مقدار برگشتی پاسخ‌های ناموفق و استثناها |
| `Authentication` | ‏wrapper و گزینه‌های ارسال | اعتبارنامه‌ها و توکن‌ها |
| `CustomAction*`، ‏`CustomValidator*` | گزینه‌های ارسال | ‏hookهای اطراف سریالایزیشن و دیسریالایزیشن |
| `ReportedStatusResolver` | گزینه‌های ارسال | بازطبقه‌بندی وضعیتی که به inspector گزارش می‌شود |
| `OnBeforeRequest`، ‏`OnAfterResponse` | `RestApiRequest` | بررسی یا تغییر پیام‌های HTTP خام |
| `ExecutionContext` | `RestApiClientAbstractWrapper<TContext>` | ‏scope محیطی اطراف هر ارسال |
| `LogException`، ‏`LogCustomException` | wrapper | ثبت خطاها |
| `RestApiJsonSettings.Use` | فرایند | قرارداد JSON |

## نکات طراحی و دام‌ها

- **wrapperها برای هر فراخوانی یک `RestApiClient` می‌سازند**، اما بخش پرهزینه — یعنی `HttpClient` و handler آن — در pool است، پس این کار ارزان است.
- **wrapper تعیین می‌کند «موفقیت» یعنی چه** (200/201/202). ‏`RestApiClient` این کار را نمی‌کند.
- **سیاست‌ها داخل لایه انتقال اجرا می‌شوند**، پیش از بررسی وضعیت wrapper. سیاستی که redirect را دنبال یا توکن را تازه می‌کند، پاسخ *نهایی* را به wrapper برمی‌گرداند.
- **گزینه‌ها توسط متدهای کمکی clone می‌شوند.** نکته clone برای `ResponseEncoding` و `SslProtocolType` را در [README](../../README.fa.md#مرجع-گزینههای-ارسال) ببینید.
- **تنظیمات JSON استاتیک.** ‏`RestApiJsonSettings` را یک بار برای هر فرایند پیکربندی کنید، ترجیحاً در سازنده static هر کلاس کلاینت.

همچنین ببینید: [سریالایزیشن](serialization.md) · [سیاست‌ها و مدیریت خطا](policies-and-error-handling.md) ·
[لاگ‌گیری و ماسک کردن](logging-and-masking.md) · [نمایشگر HTML لاگ](html-log-viewer.md)
