**زبان / Language:** فارسی | [English](../serialization.md) · [بازگشت به README](../../README.fa.md)

# سریالایزیشن و نوع محتوا

این راهنما توضیح می‌دهد RestApiCommunication چگونه اشیای درخواست را به بدنه HTTP (یا query string) تبدیل می‌کند، چگونه بدنه پاسخ را دوباره به شیء تبدیل می‌کند و چگونه می‌توان هر دو را کنترل کرد.

## فهرست

- [یک فراخوانی نوع‌دار چگونه سریالایز می‌شود](#یک-فراخوانی-نوع‌دار-چگونه-سریالایز-میشود)
- [انواع سریالایزر](#انواع-سریالایزر)
- [انواع محتوا](#انواع-محتوا)
- [JSON ‏(Newtonsoft.Json)](#json-newtonsoftjson)
  - [آرایه‌های JSON](#آرایههای-json)
  - [بدنه‌هایی که JSON نیستند](#بدنههایی-که-json-نیستند)
- [XML](#xml)
- [SOAP](#soap)
- [GraphQL](#graphql)
- [Form-urlencoded](#form-urlencoded)
- [Query string](#query-string)
- [سریالایزیشن سفارشی](#سریالایزیشن-سفارشی)
- [رشته‌های خام، بایت‌ها و multipart](#رشتههای-خام-بایتها-و-multipart)
- [دیسریالایزیشن پاسخ و encoding](#دیسریالایزیشن-پاسخ-و-encoding)
- [hookهای اطراف (دی)سریالایزیشن](#hookهای-اطراف-دیسریالایزیشن)
- [بسته‌بندی نتایج به‌جای پرتاب استثنا](#بستهبندی-نتایج-بهجای-پرتاب-استثنا)
- [بهترین روش‌ها و دام‌ها](#بهترین-روشها-و-دامها)

## یک فراخوانی نوع‌دار چگونه سریالایز می‌شود

متدهای کمکی نوع‌دار در `TransmitExtensions` (فضای نام `RestApiCommunication.Extensions`) سه کار انجام می‌دهند:

1. گزینه‌های ارسال را clone می‌کنند و `Serializer`، ‏`Deserializer`، ‏`RequestContentType` و `ResponseContentType` را تنظیم می‌کنند.
2. شیء درخواست را با `RestApiSerializeHelper.Serialize` سریالایز می‌کنند و متن را به delegate ارسال (`PostDataAsync`، ‏`GetDataAsync`، ...) می‌دهند.
3. متن برگشتی را با `RestApiSerializeHelper.Deserialize<TOutput>` دیسریالایز می‌کنند.

```text
TInput ──► Serialize(Serializer) ──► text ──► transmit delegate ──► HTTP ──► text ──► Deserialize<TOutput>(Deserializer) ──► TOutput
```

متد کمکی پایه `SendObjectAsync`/`SendObject` ‏clone نمی‌کند؛ از `Serializer` و `Deserializer` که از قبل روی گزینه‌ها تنظیم شده‌اند استفاده می‌کند. وقتی به ترکیبی نیاز دارید که هیچ متد کمکی قالبی فراهم نمی‌کند، مثلاً درخواست query string با پاسخ XML، از آن استفاده کنید.

## انواع سریالایزر

مقادیر `RestApiSerializerType`:

| مقدار | درخواست | پاسخ | توضیحات |
| --- | --- | --- | --- |
| `None` | چیز معناداری نمی‌فرستد (`DummySerializer`) | ‏`default` برمی‌گرداند | توسط متد کمکی query با متن خام استفاده می‌شود |
| `Json` | ‏Newtonsoft.Json | ‏Newtonsoft.Json | پیش‌فرض |
| `JsonArrayUsingStream` | ‏Newtonsoft.Json | خواننده آرایه مبتنی بر stream ‏JSON | برای آرایه‌های بزرگ |
| `JsonArrayUsingRegex` | ‏Newtonsoft.Json | خواننده آرایه مبتنی بر عبارت منظم | خواننده آرایه جایگزین |
| `Xml` | ‏`XmlSerializer` | ‏`XmlSerializer` | |
| `QueryString` | ‏query string | **فقط ارسال** | به‌عنوان `Deserializer` ‏`NotSupportedException` پرتاب می‌کند |
| `SoapEnvelope` | پوش SOAP | پوش SOAP | ‏faultها به `RestApiSoapFaultException` تبدیل می‌شوند |
| `Custom` | ‏`ISerializable.Serialize()` | **فقط ارسال** | به‌عنوان `Deserializer` ‏`NotSupportedException` پرتاب می‌کند |
| `GraphQL` | ‏`{ "query": ..., "variables": {} }` | ‏`data` از `GraphQLResponse<T>` | وجود `errors` استثنا پرتاب می‌کند |
| `FormUrlEncoded` | بدنه form | **فقط ارسال** | به‌عنوان `Deserializer` ‏`NotSupportedException` پرتاب می‌کند |

## انواع محتوا

مقادیر `RestApiContentType` و نوع MIME آن‌ها:

| مقدار | نوع MIME |
| --- | --- |
| `None` | `text/plain` |
| `PlainText` | `text/plain` |
| `Any` | `*/*` |
| `Binary` | `application/octet-stream` |
| `Xml` | `application/xml` |
| `XmlText` | `text/xml` |
| `SoapXml` | `application/soap+xml` |
| `Json` | `application/json` |
| `JsonText` | `text/json` |
| `Html` | `text/html` |
| `FormUrlEncoded` | `application/x-www-form-urlencoded` |
| `FormMultiPart` | `multipart/form-data` |

`RequestContentType` به `Content-Type` بدنه و `ResponseContentType` به هدر `Accept` تبدیل می‌شود. سریالایزر و نوع محتوا مستقل‌اند: ‏`SendObjectAsJsonTextAsync` ‏JSON سریالایز می‌کند اما `text/json` می‌فرستد.

## JSON ‏(Newtonsoft.Json)

JSON توسط **Newtonsoft.Json** مدیریت می‌شود. ‏`JsonSerializerSettings` از برنامه میزبان از طریق `RestApiJsonSettings.Use` می‌آید:

```csharp
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using RestApiCommunication.Serializing;

RestApiJsonSettings.Use(new JsonSerializerSettings
{
    NullValueHandling = NullValueHandling.Ignore,
    ContractResolver = new CamelCasePropertyNamesContractResolver()
});
```

آن را یک بار و پیش از اولین درخواست فراخوانی کنید — معمولاً در سازنده static هر کلاس کلاینت. اگر هرگز فراخوانی نشده باشد، سریالایزیشن `InvalidOperationException` پرتاب می‌کند. تنظیمات در سطح فرایند هستند، پس همه کلاینت‌ها یک قرارداد را به اشتراک می‌گذارند؛ این کار JSON روی سیم را در سراسر برنامه یکدست نگه می‌دارد.

```csharp
public Task<Order> CreateOrderAsync(CreateOrderRequest request)
{
    using var options = new RestApiTransmitAsyncOptions(PostDataAsync);
    return request.SendObjectAsJsonAsync<CreateOrderRequest, Order>(AbsoluteUrl("orders"), options);
}

// Same payload, sent with Content-Type: text/json
public Task<Order> CreateOrderAsTextAsync(CreateOrderRequest request)
{
    using var options = new RestApiTransmitAsyncOptions(PostDataAsync);
    return request.SendObjectAsJsonTextAsync<CreateOrderRequest, Order>(AbsoluteUrl("orders"), options);
}
```

سریالایزیشن فشرده است (بدون تورفتگی). برای شکل دادن به قرارداد از attributeهای Newtonsoft مانند `[JsonProperty("name")]`، ‏`[JsonIgnore]`، ‏`[JsonConverter]` و converterهای خودتان در تنظیمات استفاده کنید.

### آرایه‌های JSON

برای endpointهایی که آرایه JSON برمی‌گردانند و به مدیریت خاصی نیاز دارند، ‏deserializer را صریحاً تنظیم کنید و از متد کمکی پایه `SendObjectAsync` استفاده کنید، چون متدهای کمکی مخصوص هر قالب (`SendObjectAsJsonAsync`، ...) مقدار `Deserializer` را روی clone خود بازنشانی می‌کنند:

```csharp
using var options = new RestApiTransmitAsyncOptions(GetDataAsync)
{
    Deserializer = RestApiSerializerType.JsonArrayUsingStream
};
List<Order> orders = await dummy.SendObjectAsync<DummySerializable, List<Order>>("orders", options);
```

یک آرایه JSON معمولی با deserializer پیش‌فرض `Json` نیز به `List<T>` یا `T[]` دیسریالایز می‌شود.

### بدنه‌هایی که JSON نیستند

بدنه پاسخی که اصلاً JSON نیست (مثلاً صفحه خطای HTML یک پراکسی) به `default` دیسریالایز می‌شود، مگر اینکه عملیات دربرگیرنده `RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true)` را باز کرده باشد — در آن صورت `RestApiDeserializationException<T>` پرتاب می‌شود. تنظیم صریح `ThrowErrorOnDeserializationError = false` حتی داخل چنین scopeی همچنان `default` برمی‌گرداند. این بررسی بدنه‌ای را JSON می‌داند که پس از حذف فاصله‌ها یک شیء، آرایه، رشته داخل گیومه، عدد، ‏`true`، ‏`false` یا `null` باشد.

```csharp
using RestApiCommunication.Client;

using (RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true))
{
    // An HTML error page now throws RestApiDeserializationException<Order> instead of returning null.
    using var options = new RestApiTransmitAsyncOptions(GetDataAsync);
    Order order = await dummy.SendDummyReceiveAsJsonAsync<Order>("orders/42", options);
}
```

## XML

```csharp
using System.Xml.Serialization;

[XmlRoot("InventoryRequest")]
public sealed class InventoryRequest
{
    public string HotelCode { get; set; }
}

[XmlRoot("InventoryResponse")]
public sealed class InventoryResponse
{
    public int Available { get; set; }
}

public Task<InventoryResponse> GetInventoryAsync(InventoryRequest request)
{
    using var options = new RestApiTransmitAsyncOptions(PostDataAsync);
    return request.SendObjectAsXmlAsync<InventoryRequest, InventoryResponse>("inventory", options);      // application/xml
}

public Task<InventoryResponse> GetInventoryTextAsync(InventoryRequest request)
{
    using var options = new RestApiTransmitAsyncOptions(PostDataAsync);
    return request.SendObjectAsXmlTextAsync<InventoryRequest, InventoryResponse>("inventory", options);  // text/xml
}
```

XML از `System.Xml.Serialization.XmlSerializer` استفاده می‌کند، پس attributeهای معمول XML اعمال می‌شوند (`[XmlRoot]`، ‏`[XmlElement]`، ‏`[XmlAttribute]`، ‏`[XmlArray]`، ‏`[XmlIgnore]`). وقتی دیسریالایزیشن XML شکست بخورد و بدنه یک SOAP fault باشد، به‌جای `RestApiDeserializationException<T>` استثنای `RestApiSoapFaultException` پرتاب می‌شود.

## SOAP

```csharp
using RestApiCommunication.Enums;
using RestApiCommunication.Model;
using RestApiCommunication.Model.Soap;
using RestApiCommunication.Model.Soap.SoapHeaders;

public async Task<GetWeatherResponse> GetWeatherAsync(GetWeatherRequest request)
{
    using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
    {
        SoapOptions = new RestApiSoapOptions
        {
            SoapVersion = RestApiSoapVersion.SoapV11,          // SoapV12 sends application/soap+xml
            SoapAction = "http://example.com/weather/GetWeather",
            Headers = [new RestApiSecuritySoapHeaderSimple { Username = "user", Password = "secret" }]
        }
    };

    RestApiResponseSoapEnvelope<GetWeatherResponse> envelope =
        await request.SendObjectAsSoapMessageAsync<GetWeatherRequest, GetWeatherResponse>("weather.asmx", options);

    return envelope.Body.Content;
}

// Or get the body content directly:
public Task<GetWeatherResponse> GetWeatherContentAsync(GetWeatherRequest request)
{
    using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
    {
        SoapOptions = new RestApiSoapOptions { SoapAction = "http://example.com/weather/GetWeather" }
    };
    return request.SendObjectAsSoapContentAsync<GetWeatherRequest, GetWeatherResponse>("weather.asmx", options);
}

public sealed class GetWeatherRequest
{
    public string City { get; set; }
}

public sealed class GetWeatherResponse
{
    public double Temperature { get; set; }
}
```

- `SendObjectAsSoapMessageAsync` مقدار `RestApiResponseSoapEnvelope<TOutput>` ‏(`Header`، ‏`Body`) را برمی‌گرداند؛ ‏`Body.Content` عنصری را که با `TOutput` مطابقت دارد پیدا و دیسریالایز می‌کند و `Body.XmlContent` عنصر خام بدنه را در اختیار می‌گذارد.
- `SendObjectAsSoapContentAsync` مستقیماً `TOutput` را برمی‌گرداند.
- ‏SOAP 1.1 از `Content-Type: text/xml` و SOAP 1.2 از `application/soap+xml` استفاده می‌کند.
- `SoapAction` در صورت تنظیم، به‌صورت هدر `SOAPAction` اضافه می‌شود.
- `RestApiSoapOptions` همچنین دارای `BodyTagName`، ‏`CustomSoapEnvelopePrefix` (پیش‌فرض `s`)، ‏`CustomSoapEnvelopeAttributes`، ‏`RequestNamespace`، ‏`OmitXmlDeclaration` (پیش‌فرض `true`)، ‏`PreserveWhiteSpaces` (پیش‌فرض `true`)، ‏`UseDotNetBuiltInXmlSerializer`، ‏`IncludeAlsoPublicFieldsInSerialization`، ‏`XmlAttributeOverrides`، ‏`XmlNamespaces` و `AdditionalObjectsToEmbedInBody` ‏(`RestApiRequestSoapBodyExtObject`) است.
- هدرهای SOAP داخلی: ‏`RestApiActionSoapHeader`، ‏`RestApiMessageIdSoapHeader`، ‏`RestApiSessionIdSoapHeader`، ‏`RestApiReplyToSoapHeader`، ‏`RestApiToSoapHeader`، ‏`RestApiSecuritySoapHeaderSimple`، ‏`RestApiSecuritySoapHeaderComplex` (یک timestamp ‏`Created` اضافه می‌کند). هدرهای سفارشی `IRestApiSoapHeader` را پیاده‌سازی می‌کنند.
- ‏SOAP faultها به‌صورت `RestApiSoapFaultException` ظاهر می‌شوند، با `FaultCode`، ‏`SubCode`، ‏`Reason`، ‏`FaultActor` و `AdditionalDetails`.

```csharp
using RestApiCommunication.Exceptions;

try
{
    using var options = new RestApiTransmitAsyncOptions(PostDataAsync);
    var weather = await new GetWeatherRequest { City = "Dubai" }
        .SendObjectAsSoapContentAsync<GetWeatherRequest, GetWeatherResponse>("weather.asmx", options);
}
catch (RestApiSoapFaultException fault)
{
    Console.WriteLine($"SOAP fault {fault.FaultCode}: {fault.Reason}");
}
```

## GraphQL

سریالایزر GraphQL مقدار `{ "query": ..., "variables": {} }` را می‌فرستد. متن query از `ISerializable.Serialize()` شیء درخواست می‌آید:

```csharp
using RestApiCommunication.Interfaces;

public sealed class ProductsQuery : ISerializable
{
    public string Serialize() => "query { products { id name price } }";
}

public sealed class ProductsData
{
    public List<Product> Products { get; set; }
}

public sealed class Product
{
    public string Id { get; set; }
    public string Name { get; set; }
    public decimal Price { get; set; }
}

public Task<ProductsData> GetProductsAsync()
{
    using var options = new RestApiTransmitAsyncOptions(PostDataAsync);
    return new ProductsQuery().SendObjectAsGraphQLAsync<ProductsQuery, ProductsData>("graphql", options);
}
```

پاسخ به‌صورت `GraphQLResponse<TOutput>` خوانده می‌شود؛ متد کمکی `data` آن را برمی‌گرداند. اگر پاسخ شامل `errors` باشد، ‏`RestApiDeserializationException<TOutput>` پرتاب می‌شود (مگر اینکه `ThrowErrorOnDeserializationError` برابر `false` باشد). ‏`ToGraphQLString()` یک رشته را برای قرار دادن در query ‏escape می‌کند.

```csharp
using RestApiCommunication.Extensions;

public sealed class ProductByNameQuery(string name) : ISerializable
{
    public string Serialize() => "{ product(name: " + name.ToGraphQLString() + ") { id price } }";
}
```

اگر شیء درخواست `ISerializable` را پیاده‌سازی نکند، فیلد `query` برابر `null` است. خط `Transmit:` در لاگ مقدار `ser=GraphQL` را ثبت می‌کند تا cURL ساخته‌شده بدنه را فشرده کند.

## Form-urlencoded

```csharp
using RestApiCommunication.Serializing.Serializable;

public Task<TokenResponse> GetTokenAsync()
{
    var form = new FormUrlEncodedSerializable(new Dictionary<string, string>
    {
        ["grant_type"] = "client_credentials",
        ["client_id"] = "my-client",
        ["client_secret"] = "my-secret"
    });

    using var options = new RestApiTransmitAsyncOptions(PostDataAsync);
    return form.SendObjectAsFormUrlEncodedReceiveAsJsonAsync<FormUrlEncodedSerializable, TokenResponse>("oauth/token", options);
}

public sealed class TokenResponse
{
    [JsonProperty("access_token")]
    public string AccessToken { get; set; }

    [JsonProperty("expires_in")]
    public int ExpiresIn { get; set; }
}
```

سریالایزر یک `FormUrlEncodedSerializable` (که می‌تواند از `Dictionary<string, string>` یا `NameValueCollection` ساخته شود)، هر `ISerializable` یا یک `IEnumerable<KeyValuePair<string, string>>` را می‌پذیرد. هر چیز دیگری به `null` سریالایز می‌شود.

## Query string

```csharp
using Newtonsoft.Json;
using RestApiCommunication.Attributes;

public sealed class SearchRequest
{
    [JsonProperty("q")]
    public string Query { get; set; }

    public int Page { get; set; }

    [RestApiQueryStringNameOnly]
    public bool? IncludeSoldOut { get; set; }   // emits "&IncludeSoldOut" instead of "&IncludeSoldOut=True"

    [JsonIgnore]
    public string InternalNote { get; set; }
}

public Task<SearchResponse> SearchAsync(SearchRequest request)
{
    using var options = new RestApiTransmitAsyncOptions(GetDataAsync);
    return request.SendObjectAsQueryStringReceiveAsJsonAsync<SearchRequest, SearchResponse>("search", options);
}

// JSON response, but ask for text/json
public Task<SearchResponse> SearchJsonTextAsync(SearchRequest request)
{
    using var options = new RestApiTransmitAsyncOptions(GetDataAsync);
    return request.SendObjectAsQueryStringReceiveAsJsonTextAsync<SearchRequest, SearchResponse>("search", options);
}

// Raw text response
public Task<string> SearchRawAsync(SearchRequest request)
{
    using var options = new RestApiTransmitAsyncOptions(GetDataAsync);
    return request.SendObjectAsQueryStringReceiveAsPlainTextAsync(AbsoluteUrl("search"), options);
}

// No request payload at all
public Task<SearchResponse> ListAsync()
{
    using var options = new RestApiTransmitAsyncOptions(GetDataAsync);
    return dummy.SendDummyReceiveAsJsonAsync<SearchResponse>("search", options);
}

public sealed class SearchResponse
{
    public int Total { get; set; }
}
```

قواعد:

- پراپرتی‌های null نادیده گرفته می‌شوند.
- `[JsonIgnore]` یک پراپرتی را حذف می‌کند؛ `[JsonProperty("name")]` نام کلید را عوض می‌کند.
- `[RestApiQueryStringNameOnly]` کلید را بدون `=value` تولید می‌کند، و فقط وقتی مقدار `null` نباشد.
- مقادیر boolean به‌صورت `true`/`false` نوشته می‌شوند.
- نمونه‌های `IDictionary` و `ExpandoObject` به‌صورت ورودی‌هایشان نوشته می‌شوند؛ مقادیر dictionary به‌صورت URL-encoded هستند.
- مجموعه‌ها کلید را برای هر آیتم تکرار می‌کنند؛ آیتم‌هایی که جفت کلید/مقدار هستند به‌صورت `key=value` نوشته می‌شوند.
- اگر شیء درخواست `ISerializable` را پیاده‌سازی کند، نتیجه `Serialize()` آن به‌عنوان query string استفاده می‌شود.
- ‏query string سریالایزشده در `RestApiRequest.Content` قرار می‌گیرد؛ چون فعل GET (یا DELETE/HEAD) است، لایه انتقال آن را با `?` به URL اضافه می‌کند.

## سریالایزیشن سفارشی

یک قالب درخواست سفارشی را می‌توان با پیاده‌سازی `ISerializable` و تنظیم `Serializer = RestApiSerializerType.Custom` ارسال کرد:

```csharp
using RestApiCommunication.Enums;
using RestApiCommunication.Interfaces;

public sealed class CsvUpload : ISerializable
{
    public string Serialize() => "sku,quantity\nABC-1,2\n";
}

public Task<UploadResult> UploadCsvAsync(CsvUpload upload)
{
    using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
    {
        Serializer = RestApiSerializerType.Custom,
        Deserializer = RestApiSerializerType.Json,
        RequestContentType = RestApiContentType.PlainText
    };
    return upload.SendObjectAsync<CsvUpload, UploadResult>("import", options);
}

public sealed class UploadResult
{
    public int Imported { get; set; }
}
```

اینجا از `SendObjectAsync` پایه استفاده کنید: یک متد کمکی قالب، ‏`Serializer` را روی clone خود بازنویسی می‌کند.

## رشته‌های خام، بایت‌ها و multipart

در سطح پایین، ‏`RestApiRequest.Content` همان‌طور ارسال می‌شود و `CustomHttpContent` هر `HttpContent` را می‌فرستد:

```csharp
var transmitOptions = new RestApiTransmitAsyncOptions((_, _, _) => Task.FromResult(string.Empty));
using var client = new RestApiClient(new RestApiClientOptions(transmitOptions), new RestApiDummyMessageInspector());

var multipart = new MultipartFormDataContent();
multipart.Add(new StringContent("report"), "title");
multipart.Add(new ByteArrayContent(File.ReadAllBytes("report.pdf")), "file", "report.pdf");

var request = new RestApiRequest
{
    Url = "https://api.example.com/v1/uploads",
    CustomHttpContent = multipart
};
RestApiResponse response = await client.PostAsync(request, transmitOptions);
```

داخل یک wrapper، ‏`PostMultipartAsync`، ‏`PutMultipartAsync` و `PatchMultipartAsync` یک `HttpContent` می‌فرستند و `DeleteDataWithBodyAsync` یک DELETE همراه بدنه ارسال می‌کند.

## دیسریالایزیشن پاسخ و encoding

به‌طور پیش‌فرض بدنه پاسخ با charset اعلام‌شده توسط سرور decode می‌شود و در غیر این صورت با UTF-8. ‏`ResponseEncoding` را روی گزینه‌های ارسال فقط برای endpointی تنظیم کنید که یک code page قدیمی را بدون اعلام آن برمی‌گرداند:

```csharp
using var options = new RestApiTransmitAsyncOptions(GetDataAsync)
{
    ResponseEncoding = System.Text.Encoding.GetEncoding(1256)
};
```

**دام:** متدهای کمکی مخصوص هر قالب گزینه‌ها را clone می‌کنند و clone مقدار `ResponseEncoding` را کپی نمی‌کند. چنین گزینه‌هایی را به `SendObjectAsync` پایه بدهید، یا encoding را از مسیر کلاینت سطح پایین تنظیم کنید.

`ThrowErrorOnDeserializationError = false` باعث می‌شود parse ناموفق به‌جای پرتاب `RestApiDeserializationException<T>` مقدار `default` برگرداند. ‏`ThrowErrorOnSerializationError` همین کار را برای سریالایزیشن درخواست انجام می‌دهد.

بدنه پاسخ خالی وقتی `ThrowErrorOnEmptyResponse` برابر `true` باشد (پیش‌فرض) ‏`RestApiEmptyResponseException` پرتاب می‌کند. برای endpointهایی که به‌طور مشروع محتوایی برنمی‌گردانند، مانند `204 No Content`، آن را `false` کنید.

## hookهای اطراف (دی)سریالایزیشن

| ‏Hook | امضا | زمان اجرا |
| --- | --- | --- |
| `CustomActionBeforeSerialization` | `Action` | پیش از سریالایز شدن درخواست |
| `CustomActionAfterSerialization` | `Action<RestApiRequest>` | در لایه انتقال، پیش از ساخته شدن پیام HTTP |
| `CustomValidatorAfterSerialization` | `Action<string>` | روی متن درخواست سریالایزشده |
| `CustomValidatorBeforeDeserialization` | `Action<string>` | روی متن خام پاسخ، پس از سیاست‌ها |
| `CustomActionBeforeDeserialization` | `Action<RestApiResponse>` | روی پاسخ، پیش از برگرداندن آن |
| `CustomActionAfterDeserialization` | `Action` | پس از دیسریالایزیشن (حتی هنگام خطا) |

```csharp
using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
{
    CustomValidatorBeforeDeserialization = body =>
    {
        if (body is not null && body.Contains("\"maintenance\":true"))
            throw new InvalidOperationException("The service is in maintenance mode.");
    }
};
```

## بسته‌بندی نتایج به‌جای پرتاب استثنا

```csharp
using var options = new RestApiTransmitAsyncOptions(PostDataAsync);

var request = new CreateOrderRequest { Sku = "ABC-1", Quantity = 2 };

RestApiTypedResponseWrapper<Order> result = await request.ReceiveAsWrappedTypedResponseAsync(
    AbsoluteUrl("orders"),
    (req, url, opts) => req.SendObjectAsJsonAsync<CreateOrderRequest, Order>(url, opts),
    options);

if (!result.Success)
    foreach (var ex in result.Exceptions)
        Console.WriteLine(ex.Message);
else
    Console.WriteLine(result.Response.Id);
```

`RestApiTypedResponseWrapper<T>` اعضای `Response`، ‏`Success`، ‏`StatusCode`، ‏`Exceptions`، ‏`HasExceptions`، ‏`Errors` و `HasErrors` را ارائه می‌کند. هر استثنایی که delegate ارسال پرتاب کند در `Exceptions` ثبت می‌شود و `Success` برابر `false` می‌شود.

## بهترین روش‌ها و دام‌ها

- `RestApiJsonSettings` را در سازنده static هر کلاس کلاینت پیکربندی کنید.
- متدهای کمکی قالب را ترجیح دهید؛ از `SendObjectAsync` فقط برای ترکیب‌های سفارشی استفاده کنید.
- به یاد داشته باشید `QueryString`، ‏`FormUrlEncoded` و `Custom` نمی‌توانند به‌عنوان `Deserializer` استفاده شوند.
- برای پاسخ‌های `204` مقدار `ThrowErrorOnEmptyResponse = false` را تنظیم کنید.
- اطراف عملیاتی که در آن صفحه خطای HTML نباید بی‌صدا به `null` تبدیل شود از `RestApiTransmissionScope` استفاده کنید.
- `TInput`/`TOutput` باید نوع ارجاعی باشند؛ نوع‌های primitive را در یک کلاس بپیچید یا متن خام درخواست کنید.

همچنین ببینید: [معماری](architecture.md) · [سیاست‌ها و مدیریت خطا](policies-and-error-handling.md) ·
[لاگ‌گیری و ماسک کردن](logging-and-masking.md)
