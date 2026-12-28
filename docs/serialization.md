# Serialization and content types

[Back to README](../README.md)

## How a typed call is serialized

The typed helpers in `TransmitExtensions` (namespace `RestApiCommunication.Extensions`) do three things:

1. Clone the transmit options and set `Serializer`, `Deserializer`, `RequestContentType` and `ResponseContentType`.
2. Serialize the request object with `RestApiSerializeHelper.Serialize` and pass the text to the transmit delegate (`PostDataAsync`, `GetDataAsync`, ...).
3. Deserialize the returned text with `RestApiSerializeHelper.Deserialize<TOutput>`.

`RestApiSerializerType` values: `None`, `Json`, `JsonArrayUsingStream`, `JsonArrayUsingRegex`, `Xml`,
`QueryString`, `SoapEnvelope`, `Custom`, `GraphQL`, `FormUrlEncoded`. `QueryString`, `FormUrlEncoded`
and `Custom` are send-only; using one as `Deserializer` throws `NotSupportedException`.

`RestApiContentType` values and their MIME types: `None`/`PlainText` (`text/plain`), `Any` (`*/*`),
`Binary` (`application/octet-stream`), `Xml` (`application/xml`), `XmlText` (`text/xml`),
`SoapXml` (`application/soap+xml`), `Json` (`application/json`), `JsonText` (`text/json`),
`Html` (`text/html`), `FormUrlEncoded` (`application/x-www-form-urlencoded`),
`FormMultiPart` (`multipart/form-data`).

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
If it was never called, serialization throws `InvalidOperationException`.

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

For endpoints that return a JSON array that needs special handling, set the deserializer explicitly and use the base helper `SendObjectAsync`, because the format-specific helpers (`SendObjectAsJsonAsync`, ...) reset `Deserializer` on their clone:

```csharp
using var options = new RestApiTransmitAsyncOptions(GetDataAsync)
{
    Deserializer = RestApiSerializerType.JsonArrayUsingStream
};
List<Order> orders = await dummy.SendObjectAsync<DummySerializable, List<Order>>("orders", options);
```

A response body that is not JSON at all (for example an HTML error page from a proxy) deserializes to
`default`, unless the surrounding operation opened
`RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true)` — then it raises
`RestApiDeserializationException<T>`.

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

XML uses `System.Xml.Serialization.XmlSerializer`, so the usual XML attributes apply.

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
```

- `SendObjectAsSoapMessageAsync` returns `RestApiResponseSoapEnvelope<TOutput>` (`Header`, `Body`);
  `Body.Content` finds and deserializes the element that matches `TOutput`.
- `SendObjectAsSoapContentAsync` returns `TOutput` directly.
- `RestApiSoapOptions` also has `BodyTagName`, `CustomSoapEnvelopePrefix` (default `s`),
  `CustomSoapEnvelopeAttributes`, `RequestNamespace`, `OmitXmlDeclaration`, `PreserveWhiteSpaces`,
  `UseDotNetBuiltInXmlSerializer`, `XmlAttributeOverrides`, `XmlNamespaces` and
  `AdditionalObjectsToEmbedInBody`.
- Built-in SOAP headers: `RestApiActionSoapHeader`, `RestApiMessageIdSoapHeader`,
  `RestApiReplyToSoapHeader`, `RestApiToSoapHeader`, `RestApiSecuritySoapHeaderSimple`,
  `RestApiSecuritySoapHeaderComplex`.
- SOAP faults surface as `RestApiSoapFaultException`.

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

public Task<ProductsData> GetProductsAsync()
{
    using var options = new RestApiTransmitAsyncOptions(PostDataAsync);
    return new ProductsQuery().SendObjectAsGraphQLAsync<ProductsQuery, ProductsData>("graphql", options);
}
```

The response is read as `GraphQLResponse<TOutput>`; the helper returns its `data`. If the response
contains `errors`, `RestApiDeserializationException<TOutput>` is thrown (unless
`ThrowErrorOnDeserializationError` is `false`). `ToGraphQLString()` escapes a string for embedding in a query.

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
```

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
```

Null properties are skipped.

## Raw strings, bytes and multipart

At the low level, `RestApiRequest.Content` is sent as-is, and `CustomHttpContent` sends any `HttpContent`:

```csharp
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

A custom request format can be sent by implementing `ISerializable` and setting
`Serializer = RestApiSerializerType.Custom`.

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

`ThrowErrorOnDeserializationError = false` makes a failed parse return `default` instead of throwing
`RestApiDeserializationException<T>`. `ThrowErrorOnSerializationError` does the same for request serialization.

## Wrapping results instead of throwing

```csharp
using var options = new RestApiTransmitAsyncOptions(PostDataAsync);

RestApiTypedResponseWrapper<Order> result = await request.ReceiveAsWrappedTypedResponseAsync(
    AbsoluteUrl("orders"),
    (req, url, opts) => req.SendObjectAsJsonAsync<CreateOrderRequest, Order>(url, opts),
    options);

if (!result.Success)
    foreach (var ex in result.Exceptions)
        Console.WriteLine(ex.Message);
```
