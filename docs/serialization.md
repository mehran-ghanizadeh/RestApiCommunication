**Language:** English | [فارسی (Persian)](fa/serialization.md) · [Back to README](../README.md)

# Serialization and content types

This guide explains how RestApiCommunication turns request objects into HTTP bodies (or query strings),
how it turns response bodies back into objects, and how to control both.

## Contents

- [How a typed call is serialized](#how-a-typed-call-is-serialized)
- [Serializer types](#serializer-types)
- [Content types](#content-types)
- [JSON (Newtonsoft.Json)](#json-newtonsoftjson)
  - [JSON arrays](#json-arrays)
  - [Bodies that are not JSON](#bodies-that-are-not-json)
- [XML](#xml)
- [SOAP](#soap)
- [GraphQL](#graphql)
- [Form-urlencoded](#form-urlencoded)
- [Query string](#query-string)
- [Custom serialization](#custom-serialization)
- [Raw strings, bytes and multipart](#raw-strings-bytes-and-multipart)
- [Response deserialization and encoding](#response-deserialization-and-encoding)
- [Hooks around (de)serialization](#hooks-around-deserialization)
- [Wrapping results instead of throwing](#wrapping-results-instead-of-throwing)
- [Best practices and gotchas](#best-practices-and-gotchas)

## How a typed call is serialized

The typed helpers in `TransmitExtensions` (namespace `RestApiCommunication.Extensions`) do three things:

1. Clone the transmit options and set `Serializer`, `Deserializer`, `RequestContentType` and `ResponseContentType`.
2. Serialize the request object with `RestApiSerializeHelper.Serialize` and pass the text to the transmit delegate (`PostDataAsync`, `GetDataAsync`, ...).
3. Deserialize the returned text with `RestApiSerializeHelper.Deserialize<TOutput>`.

```text
TInput ──► Serialize(Serializer) ──► text ──► transmit delegate ──► HTTP ──► text ──► Deserialize<TOutput>(Deserializer) ──► TOutput
```

The base helper `SendObjectAsync`/`SendObject` does not clone; it uses the `Serializer` and
`Deserializer` already set on the options. Use it when you need a combination that no format helper
provides, for example a query-string request with an XML response.

## Serializer types

`RestApiSerializerType` values:

| Value | Request | Response | Notes |
| --- | --- | --- | --- |
| `None` | sends nothing meaningful (`DummySerializer`) | returns `default` | used by the plain-text query helper |
| `Json` | Newtonsoft.Json | Newtonsoft.Json | default |
| `JsonArrayUsingStream` | Newtonsoft.Json | array reader based on a JSON stream | for large arrays |
| `JsonArrayUsingRegex` | Newtonsoft.Json | array reader based on regular expressions | alternative array reader |
| `Xml` | `XmlSerializer` | `XmlSerializer` | |
| `QueryString` | query string | **send-only** | as `Deserializer` throws `NotSupportedException` |
| `SoapEnvelope` | SOAP envelope | SOAP envelope | faults become `RestApiSoapFaultException` |
| `Custom` | `ISerializable.Serialize()` | **send-only** | as `Deserializer` throws `NotSupportedException` |
| `GraphQL` | `{ "query": ..., "variables": {} }` | `data` of `GraphQLResponse<T>` | `errors` throw |
| `FormUrlEncoded` | form body | **send-only** | as `Deserializer` throws `NotSupportedException` |

## Content types

`RestApiContentType` values and their MIME types:

| Value | MIME type |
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

`RequestContentType` becomes the `Content-Type` of the body; `ResponseContentType` becomes the
`Accept` header. The serializer and the content type are independent: `SendObjectAsJsonTextAsync`
serializes JSON but sends `text/json`.

## JSON (Newtonsoft.Json)

JSON is handled by **Newtonsoft.Json**. The `JsonSerializerSettings` come from the host application
through `RestApiJsonSettings.Use`:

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

Call it once, before the first request — typically in the static constructor of each client class.
If it was never called, serialization throws `InvalidOperationException`. The settings are process-wide,
so every client shares one contract; this keeps the JSON on the wire consistent across the application.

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

Serialization is compact (not indented). Use Newtonsoft attributes such as `[JsonProperty("name")]`,
`[JsonIgnore]`, `[JsonConverter]` and your own converters in the settings to shape the contract.

### JSON arrays

For endpoints that return a JSON array that needs special handling, set the deserializer explicitly and use the base helper `SendObjectAsync`, because the format-specific helpers (`SendObjectAsJsonAsync`, ...) reset `Deserializer` on their clone:

```csharp
using var options = new RestApiTransmitAsyncOptions(GetDataAsync)
{
    Deserializer = RestApiSerializerType.JsonArrayUsingStream
};
List<Order> orders = await dummy.SendObjectAsync<DummySerializable, List<Order>>("orders", options);
```

A normal JSON array also deserializes with the default `Json` deserializer into `List<T>` or `T[]`.

### Bodies that are not JSON

A response body that is not JSON at all (for example an HTML error page from a proxy) deserializes to
`default`, unless the surrounding operation opened
`RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true)` — then it raises
`RestApiDeserializationException<T>`. An explicit `ThrowErrorOnDeserializationError = false` still
returns `default` even inside such a scope. The check treats a body as JSON when, after trimming, it is
an object, an array, a quoted string, a number, `true`, `false` or `null`.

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

XML uses `System.Xml.Serialization.XmlSerializer`, so the usual XML attributes apply (`[XmlRoot]`,
`[XmlElement]`, `[XmlAttribute]`, `[XmlArray]`, `[XmlIgnore]`). When XML deserialization fails and
the body is a SOAP fault, `RestApiSoapFaultException` is thrown instead of
`RestApiDeserializationException<T>`.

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

- `SendObjectAsSoapMessageAsync` returns `RestApiResponseSoapEnvelope<TOutput>` (`Header`, `Body`);
  `Body.Content` finds and deserializes the element that matches `TOutput`, and `Body.XmlContent`
  exposes the raw body element.
- `SendObjectAsSoapContentAsync` returns `TOutput` directly.
- SOAP 1.1 uses `Content-Type: text/xml`; SOAP 1.2 uses `application/soap+xml`.
- `SoapAction`, when set, is added as a `SOAPAction` header.
- `RestApiSoapOptions` also has `BodyTagName`, `CustomSoapEnvelopePrefix` (default `s`),
  `CustomSoapEnvelopeAttributes`, `RequestNamespace`, `OmitXmlDeclaration` (default `true`),
  `PreserveWhiteSpaces` (default `true`), `UseDotNetBuiltInXmlSerializer`,
  `IncludeAlsoPublicFieldsInSerialization`, `XmlAttributeOverrides`, `XmlNamespaces` and
  `AdditionalObjectsToEmbedInBody` (`RestApiRequestSoapBodyExtObject`).
- Built-in SOAP headers: `RestApiActionSoapHeader`, `RestApiMessageIdSoapHeader`,
  `RestApiSessionIdSoapHeader`, `RestApiReplyToSoapHeader`, `RestApiToSoapHeader`,
  `RestApiSecuritySoapHeaderSimple`, `RestApiSecuritySoapHeaderComplex` (adds a `Created` timestamp).
  Custom headers implement `IRestApiSoapHeader`.
- SOAP faults surface as `RestApiSoapFaultException`, with `FaultCode`, `SubCode`, `Reason`,
  `FaultActor` and `AdditionalDetails`.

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

The GraphQL serializer sends `{ "query": ..., "variables": {} }`. The query text comes from the request
object's `ISerializable.Serialize()`:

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

The response is read as `GraphQLResponse<TOutput>`; the helper returns its `data`. If the response
contains `errors`, `RestApiDeserializationException<TOutput>` is thrown (unless
`ThrowErrorOnDeserializationError` is `false`). `ToGraphQLString()` escapes a string for embedding in a query.

```csharp
using RestApiCommunication.Extensions;

public sealed class ProductByNameQuery(string name) : ISerializable
{
    public string Serialize() => "{ product(name: " + name.ToGraphQLString() + ") { id price } }";
}
```

If the request object does not implement `ISerializable`, the `query` field is `null`. The
`Transmit:` line of the log records `ser=GraphQL` so the synthesized cURL compacts the body.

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

The serializer accepts a `FormUrlEncodedSerializable` (which can be built from a
`Dictionary<string, string>` or a `NameValueCollection`), any `ISerializable`, or an
`IEnumerable<KeyValuePair<string, string>>`. Anything else serializes to `null`.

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

Rules:

- Null properties are skipped.
- `[JsonIgnore]` drops a property; `[JsonProperty("name")]` renames the key.
- `[RestApiQueryStringNameOnly]` emits the key without `=value`, and only when the value is not `null`.
- Booleans are written as `true`/`false`.
- `IDictionary` and `ExpandoObject` instances are written as their entries; dictionary values are URL-encoded.
- Collections repeat the key for each item; items that are key/value pairs are written as `key=value`.
- If the request object implements `ISerializable`, its `Serialize()` result is used as the query string.
- The serialized query string is placed in `RestApiRequest.Content`; because the verb is GET (or DELETE/HEAD),
  the transport appends it to the URL with `?`.

## Custom serialization

A custom request format can be sent by implementing `ISerializable` and setting
`Serializer = RestApiSerializerType.Custom`:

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

Use the base `SendObjectAsync` here: a format helper would overwrite `Serializer` on its clone.

## Raw strings, bytes and multipart

At the low level, `RestApiRequest.Content` is sent as-is, and `CustomHttpContent` sends any `HttpContent`:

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

Inside a wrapper, `PostMultipartAsync`, `PutMultipartAsync` and `PatchMultipartAsync` send an
`HttpContent`, and `DeleteDataWithBodyAsync` sends a DELETE with a body.

## Response deserialization and encoding

By default the response body is decoded with the charset declared by the server, falling back to UTF-8.
Set `ResponseEncoding` on the transmit options only for an endpoint that returns a legacy code page
without declaring it:

```csharp
using var options = new RestApiTransmitAsyncOptions(GetDataAsync)
{
    ResponseEncoding = System.Text.Encoding.GetEncoding(1256)
};
```

**Gotcha:** the format-specific helpers clone the options, and the clone does not copy
`ResponseEncoding`. Pass such options to the base `SendObjectAsync`, or set the encoding through the
low-level client path.

`ThrowErrorOnDeserializationError = false` makes a failed parse return `default` instead of throwing
`RestApiDeserializationException<T>`. `ThrowErrorOnSerializationError` does the same for request serialization.

An empty response body throws `RestApiEmptyResponseException` when `ThrowErrorOnEmptyResponse` is
`true` (the default). Set it to `false` for endpoints that legitimately return no content, such as
`204 No Content`.

## Hooks around (de)serialization

| Hook | Signature | Runs |
| --- | --- | --- |
| `CustomActionBeforeSerialization` | `Action` | before the request is serialized |
| `CustomActionAfterSerialization` | `Action<RestApiRequest>` | in the transport, before the HTTP message is built |
| `CustomValidatorAfterSerialization` | `Action<string>` | on the serialized request text |
| `CustomValidatorBeforeDeserialization` | `Action<string>` | on the raw response text, after policies |
| `CustomActionBeforeDeserialization` | `Action<RestApiResponse>` | on the response, before it is returned |
| `CustomActionAfterDeserialization` | `Action` | after deserialization (also on failure) |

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

## Wrapping results instead of throwing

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

`RestApiTypedResponseWrapper<T>` exposes `Response`, `Success`, `StatusCode`, `Exceptions`,
`HasExceptions`, `Errors` and `HasErrors`. Any exception thrown by the transmit delegate is captured
in `Exceptions` and `Success` becomes `false`.

## Best practices and gotchas

- Configure `RestApiJsonSettings` in every client class's static constructor.
- Prefer the format helpers; use `SendObjectAsync` only for custom combinations.
- Remember that `QueryString`, `FormUrlEncoded` and `Custom` cannot be used as `Deserializer`.
- Set `ThrowErrorOnEmptyResponse = false` for `204` responses.
- Use `RestApiTransmissionScope` around operations where an HTML error page must not silently become `null`.
- `TInput`/`TOutput` must be reference types; wrap primitives in a class or request raw text.

See also: [Architecture](architecture.md) · [Policies and error handling](policies-and-error-handling.md) ·
[Logging and masking](logging-and-masking.md)
