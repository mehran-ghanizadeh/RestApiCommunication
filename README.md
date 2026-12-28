# RestApiCommunication

A .NET HTTP client library for REST, JSON, XML, SOAP, GraphQL, form-urlencoded and query-string APIs.
It wraps `HttpClient` with typed send helpers, pluggable serialization, authentication helpers,
response-handle policies (retry, redirect, unauthorized/token refresh), request/response logging with
sensitive-value masking, cURL reproduction, and an interactive HTML log viewer.

## Contents

- [Requirements](#requirements)
- [Installation](#installation)
- [Project structure](#project-structure)
- [Key features](#key-features)
- [Quick start](#quick-start)
  - [1. Configure the JSON contract](#1-configure-the-json-contract)
  - [2. Derive a client](#2-derive-a-client)
  - [3. Send typed requests](#3-send-typed-requests)
  - [Low-level API: `RestApiClient`, `RestApiRequest`, `RestApiResponse`](#low-level-api-restapiclient-restapirequest-restapiresponse)
- [Transmit options](#transmit-options)
- [Serialization and content types](#serialization-and-content-types)
- [Authentication](#authentication)
- [Response-handle policies](#response-handle-policies)
- [Error and exception handling](#error-and-exception-handling)
- [Timeouts and cancellation](#timeouts-and-cancellation)
- [Relay proxy headers](#relay-proxy-headers)
- [Logging, cURL synthesis and masking](#logging-curl-synthesis-and-masking)
- [HTML log viewer](#html-log-viewer)
- [Testing and local development](#testing-and-local-development)
- [Detailed guides](#detailed-guides)
- [License](#license)

## Requirements

- [.NET 10](https://dotnet.microsoft.com/) SDK
- [Newtonsoft.Json](https://www.newtonsoft.com/json) 13.0.4 (referenced by the library)
- ASP.NET Core shared framework (referenced by the library for the log-viewer middleware)

## Installation

Install the package from [NuGet.org](https://www.nuget.org/packages/RestApiCommunication):

```bash
dotnet add package RestApiCommunication
```

Or add a package reference to your project file:

```xml
<ItemGroup>
  <PackageReference Include="RestApiCommunication" Version="1.0.0" />
</ItemGroup>
```

Alternatively, the library can be consumed directly from source as a project reference:

```xml
<ItemGroup>
  <ProjectReference Include="..\RestApiCommunication\src\RestApiCommunication\RestApiCommunication.csproj" />
</ItemGroup>
```

Or, from the command line, inside your application project:

```bash
dotnet add reference path/to/RestApiCommunication/src/RestApiCommunication/RestApiCommunication.csproj
```

## Project structure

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
└── tests/RestApiCommunication.Tests/   xUnit v3 test suite
```

## Key features

- **Typed transmit helpers** — `SendObjectAsJson`, `SendObjectAsXml`, `SendObjectAsSoapMessage`,
  `SendObjectAsGraphQL`, `SendObjectAsFormUrlEncodedReceiveAsJson`, query-string variants and more,
  in synchronous and asynchronous forms.
- **Two API levels** — a high-level wrapper (`RestApiClientAbstractWrapper`) that serializes, sends and
  deserializes in one call, and a low-level `RestApiClient` that works with `RestApiRequest` and
  returns `RestApiResponse` (status code, headers, body).
- **Serialization** — JSON through Newtonsoft.Json (settings supplied by the host through
  `RestApiJsonSettings.Use`), XML/SOAP envelope writing, GraphQL request bodies, query strings and
  form-urlencoded bodies.
- **Authentication** — Basic, Bearer, custom-header tokens, username/password, network credentials and
  asynchronous bearer tokens, including token delegates used for refresh-on-401.
- **Response-handle policies** — retry on a condition, follow or surface redirects, and refresh a token
  and retry on unauthorized responses; custom policies plug into the same list.
- **Timeouts and cancellation** — per-call timeouts, caller cancellation and a watchdog that tells a
  real timeout apart from a caller that gave up.
- **Logging and masking** — request/response dumps and synthesized cURL reproductions, with passwords,
  tokens, API keys, cookies and card data masked in headers, URLs and bodies.
- **Log viewer** — `UseLogHtml` middleware that renders captured log files as HTML with
  collapsible JSON/XML trees, themes and fonts.
- **Relay proxy support** — route a request through a proxy that reads the real target URL from a
  request header.

## Quick start

### 1. Configure the JSON contract

JSON serialization uses Newtonsoft.Json with settings that the host application supplies once through
`RestApiJsonSettings.Use`. The usual place is the static constructor of your client class:

```csharp
using Newtonsoft.Json;
using RestApiCommunication.Serializing;

RestApiJsonSettings.Use(new JsonSerializerSettings
{
    NullValueHandling = NullValueHandling.Ignore
});
```

If nothing ever calls `RestApiJsonSettings.Use`, the first JSON serialization throws an
`InvalidOperationException` instead of silently using Newtonsoft's defaults.

### 2. Derive a client

The send methods of `RestApiClientAbstractWrapper` (`GetDataAsync`, `PostDataAsync`, ...) are
`protected`, so an application exposes them through its own client class:

```csharp
using System;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RestApiCommunication.Client;
using RestApiCommunication.Extensions;
using RestApiCommunication.Model;
using RestApiCommunication.Model.Authentication;
using RestApiCommunication.Model.TransmitOptions;
using RestApiCommunication.Serializing;

public sealed class OrdersClient : RestApiClientAbstractWrapper
{
    static OrdersClient() => RestApiJsonSettings.Use(new JsonSerializerSettings());

    public OrdersClient(string baseUrl, string bearerToken)
    {
        __SetEndPoint(baseUrl);                                   // base URL for relative paths
        Authentication = new RestApiBearerAccessTokenAuthentication(bearerToken);
        CustomRequestHeaders.Add(new RestApiHeader("X-Client", "orders-app"));
    }

    // GET /orders/{id}  ->  Order
    public Task<Order> GetOrderAsync(string id)
    {
        using var options = new RestApiTransmitAsyncOptions(GetDataAsync);
        return dummy.SendDummyReceiveAsJsonAsync<Order>($"orders/{id}", options);
    }

    // POST /orders  (JSON body)  ->  Order
    public Task<Order> CreateOrderAsync(CreateOrderRequest request)
    {
        using var options = new RestApiTransmitAsyncOptions(PostDataAsync);
        return request.SendObjectAsJsonAsync<CreateOrderRequest, Order>(AbsoluteUrl("orders"), options);
    }

    // PUT /orders/{id}  (JSON body)  ->  Order
    public Task<Order> UpdateOrderAsync(string id, CreateOrderRequest request)
    {
        using var options = new RestApiTransmitAsyncOptions(PutDataAsync);
        return request.SendObjectAsJsonAsync<CreateOrderRequest, Order>($"orders/{id}", options);
    }

    // DELETE /orders/{id}  ->  raw response text
    public Task<string> DeleteOrderAsync(string id)
    {
        using var options = new RestApiTransmitAsyncOptions(DeleteDataAsync);
        return DeleteDataAsync(null, $"orders/{id}", options);
    }
}

public sealed class CreateOrderRequest
{
    public string Sku { get; set; }
    public int Quantity { get; set; }
}

public sealed class Order
{
    public string Id { get; set; }
    public string Status { get; set; }
}
```

Usage:

```csharp
var client = new OrdersClient("https://api.example.com/v1", token);

Order created = await client.CreateOrderAsync(new CreateOrderRequest { Sku = "ABC-1", Quantity = 2 });
Order loaded  = await client.GetOrderAsync(created.Id);
string deleted = await client.DeleteOrderAsync(created.Id);
```

Notes:

- `__SetEndPoint` sets the base URL. `AbsoluteUrl` returns a URL unchanged when it starts with
  `http`; otherwise it joins it to the base URL.
- Passing an instance method such as `PostDataAsync` to `new RestApiTransmitAsyncOptions(...)` lets the
  options recover the owning client, so the client's `ResponseHandlePolicyList` and execution context apply.
- `dummy` is the wrapper's shared `DummySerializable`, used for requests that have no body.
- Synchronous twins exist for every helper (`SendObjectAsJson`, `GetData`, `PostData`, ...), and the
  synchronous transmit options take the timeout as a `TimeSpan` argument.

### 3. Send typed requests

| Helper (async form) | Request | Response deserialized as |
| --- | --- | --- |
| `SendObjectAsJsonAsync<TIn, TOut>` | JSON (`application/json`) | JSON |
| `SendObjectAsJsonTextAsync<TIn, TOut>` | JSON (`text/json`) | JSON |
| `SendObjectAsXmlAsync<TIn, TOut>` | XML (`application/xml`) | XML |
| `SendObjectAsXmlTextAsync<TIn, TOut>` | XML (`text/xml`) | XML |
| `SendObjectAsSoapMessageAsync<TIn, TOut>` | SOAP envelope | `RestApiResponseSoapEnvelope<TOut>` |
| `SendObjectAsSoapContentAsync<TIn, TOut>` | SOAP envelope | `TOut` |
| `SendObjectAsGraphQLAsync<TIn, TOut>` | GraphQL JSON body | `data` of the GraphQL response |
| `SendObjectAsFormUrlEncodedReceiveAsJsonAsync<TIn, TOut>` | form-urlencoded | JSON |
| `SendObjectAsQueryStringReceiveAsJsonAsync<TIn, TOut>` | query string | JSON |
| `SendObjectAsQueryStringReceiveAsJsonTextAsync<TIn, TOut>` | query string | JSON (`text/json` accept) |
| `SendObjectAsQueryStringReceiveAsPlainTextAsync<TIn>` | query string | raw `string` |
| `SendDummyReceiveAsJsonAsync<TOut>` | none (`DummySerializable`) | JSON |

Each helper clones the transmit options and overrides the serializer and content type, so the options
object you pass in is not mutated. See [Serialization and content types](docs/serialization.md).

### Low-level API: `RestApiClient`, `RestApiRequest`, `RestApiResponse`

When you need the status code and headers, or want to send a raw body, use `RestApiClient` directly:

```csharp
using System.Net;
using System.Net.Http;
using RestApiCommunication.Client;
using RestApiCommunication.Enums;
using RestApiCommunication.Extensions;
using RestApiCommunication.MessageInspector;
using RestApiCommunication.Model;
using RestApiCommunication.Model.TransmitOptions;

using var transmitOptions = new RestApiTransmitAsyncOptions((_, _, _) => Task.FromResult(string.Empty));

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

// PUT and DELETE
RestApiResponse putResponse = await client.PutAsync(
    new RestApiRequest { Url = "https://api.example.com/v1/orders/42", ContentType = RestApiContentType.Json, Content = "{\"quantity\":3}" },
    transmitOptions);
RestApiResponse deleteResponse = await client.DeleteAsync(
    new RestApiRequest { Url = "https://api.example.com/v1/orders/42" }, transmitOptions);

Console.WriteLine($"{(int)postResponse.StatusCode} {postResponse.StatusCode}: {postResponse.Content}");
Console.WriteLine(getResponse.IsSuccessStatusCode);
foreach (var header in getResponse.Headers)
    Console.WriteLine($"{header.Name}: {header.Value}");
```

- `RestApiClientExtensions` adds `Get/GetAsync`, `Post/PostAsync`, `Put/PutAsync`, `Patch/PatchAsync`,
  `Delete/DeleteAsync`, `Head`, `Options`, `Trace`, `Copy`, `Merge` and `Search` (sync and async).
- For GET, DELETE and HEAD, a non-empty `RestApiRequest.Content` is appended to the URL as a query string.
- `RestApiRequest.CustomHttpContent` sends arbitrary `HttpContent` (for example `MultipartFormDataContent`)
  for any method.
- `RestApiClient` does not throw on non-2xx status codes; inspect `StatusCode` yourself. It throws
  `RestApiEmptyResponseException` when the body is empty and `ThrowErrorOnEmptyResponse` is `true` (the default).
- `RestApiClient` implements `IDisposable` for compatibility; the underlying `HttpClient` instances are
  pooled by `RestApiHttpClientFactory`.

## Transmit options

`RestApiTransmitOptions` (synchronous) and `RestApiTransmitAsyncOptions` (asynchronous) derive from
`RestApiBaseTransmitOptions` and implement `IRestApiTransmitOptions`. The most useful members:

| Member | Default | Purpose |
| --- | --- | --- |
| `Serializer` / `Deserializer` | `Json` | Request/response format (`RestApiSerializerType`) |
| `RequestContentType` / `ResponseContentType` | `Json` | `Content-Type` sent / `Accept` requested (`RestApiContentType`) |
| `Authentication` | `null` | Per-call authentication, overrides the client's |
| `AdditionalRequestHeaders` | empty | Extra headers for this call |
| `ExceptionHandlePolicy` | `IgnoreAndReturnResponse` | What to do with failed responses and exceptions |
| `ResponseHandlePolicyList` | 401 get-token-and-retry, redirect apply (3), plus the wrapper's list | Policies run after each response |
| `ThrowErrorOnSerializationError` | `true` | Throw `RestApiSerializationException<T>` on request serialization failure |
| `ThrowErrorOnDeserializationError` | `true` | Throw `RestApiDeserializationException<T>` on response parse failure |
| `ThrowErrorOnEmptyResponse` | `true` | Throw `RestApiEmptyResponseException` on an empty body |
| `ResponseEncoding` | `null` | Force the encoding used to decode the response body |
| `SoapOptions` | `null` | SOAP version, action, headers and envelope options |
| `SslProtocolType` | default | TLS protocol selection |
| `CompletionOption` | `ResponseContentRead` | `ResponseHeadersRead` skips reading the body |
| `LogResponseBodyOnlyOnFailure` | `false` | Omit successful response bodies from the log |
| `UnescapeCharactersInLog` | `true` | Unescape the logged body |
| `ReportedStatusResolver` | `null` | Report a different status to the message inspector based on the body |
| `CancellationContext` | `null` | Timeout and cancellation token (`CancellationContext`) |
| `CustomActionBeforeSerialization`, `CustomActionAfterSerialization`, `CustomActionBeforeDeserialization`, `CustomActionAfterDeserialization` | `null` | Hooks around (de)serialization |
| `CustomValidatorAfterSerialization`, `CustomValidatorBeforeDeserialization` | `null` | Validation hooks on the serialized request / raw response |

```csharp
using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
{
    CancellationContext = CancellationContext.CreateMergedCancellationContext(cancellationToken, TimeSpan.FromSeconds(30)),
    ThrowErrorOnEmptyResponse = false,
    ExceptionHandlePolicy = RestApiExceptionHandlePolicy.ThrowException
};
options.AdditionalRequestHeaders.Add(new RestApiHeader("X-Correlation-Id", correlationId));
```

`RestApiTransmitOptions` and `RestApiTransmitAsyncOptions` are `IDisposable` because they may own a
`CancellationContext`; create them with `using`.

## Serialization and content types

- **JSON** — Newtonsoft.Json with the settings from `RestApiJsonSettings.Use`.
- **XML** — `XmlSerializer` through `RestApiXmlWriter`.
- **SOAP** — the request is wrapped in a SOAP envelope (`RestApiSoapOptions`: `SoapVersion`,
  `SoapAction`, `Headers`, namespaces); `SendObjectAsSoapMessageAsync` returns the envelope so you can
  read `Body.Content`.
- **GraphQL** — the request object must implement `ISerializable`; its `Serialize()` result becomes the
  `query` field. GraphQL `errors` raise `RestApiDeserializationException<T>`.
- **Form-urlencoded** — pass a `FormUrlEncodedSerializable`, an `ISerializable`, or an
  `IEnumerable<KeyValuePair<string, string>>`.
- **Query string** — public properties become `key=value` pairs; `[JsonProperty("name")]` renames a key,
  `[JsonIgnore]` skips it, and `[RestApiQueryStringNameOnly]` emits a bare flag (`&flag`).
- **Raw** — `RestApiSerializerType.Custom` sends whatever `ISerializable.Serialize()` returns.

Full details and samples: [docs/serialization.md](docs/serialization.md).

## Authentication

Set `Authentication` on the client (all calls) or on the transmit options (one call):

```csharp
Authentication = new RestApiBasicUserNamePasswordAuthentication("user", "password");   // Authorization: Basic base64(user:password)
Authentication = new RestApiBearerAccessTokenAuthentication(token);                     // Authorization: Bearer <token>
Authentication = new RestApiBearerAccessTokenAuthentication(force => new RestApiAccessToken { Token = tokenStore.Get(force) }); // refreshed by delegate
Authentication = new RestApiNoPrefixAccessTokenAuthentication(token);                   // Authorization: <token>
Authentication = new RestApiCustomNameAccessTokenAuthentication(token, "Token");        // Authorization: Token <token>
Authentication = new RestApiNetworkCredentialAuthentication("user", "password", "DOMAIN"); // handler credentials
```

`RestApiAsyncBearerAccessTokenAuthentication` takes an asynchronous token delegate and works with the
asynchronous transmit methods only. See [docs/policies-and-error-handling.md](docs/policies-and-error-handling.md#authentication).

## Response-handle policies

After every response, the policies in `ResponseHandlePolicyList` run in list order. By default the list
contains:

1. `RestApiResponseHandlePolicyUnauthorizedAccess.GetTokenAndRetryDefaultSettings` — on `401`, refresh
   the token through the authentication delegate and retry (5 retries, 5 s apart), when the request uses a
   token authentication with `RetryIfUnauthorizedAccessPolicyDefined = true`.
2. `RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings` — on `302`/`307`, follow the
   `Location` header (up to 3 times). `AllowAutoRedirect` on `RestApiClientOptions` is `false` by
   default, so redirects reach this policy.

```csharp
using var options = new RestApiTransmitAsyncOptions(GetDataAsync);
options.ResponseHandlePolicyList.Add(
    RestApiResponseHandlePolicyRetry.RetryIfCondition(
        retryCount: 3,
        delay: TimeSpan.FromSeconds(2),
        customValidator: body => body.Contains("\"status\":\"pending\"")));
```

See [docs/policies-and-error-handling.md](docs/policies-and-error-handling.md).

## Error and exception handling

- `RestApiException` — base type.
- `RestApiTransmitFailedException` — a response judged unacceptable; carries `StatusCode`, `Content`
  and `Target`. Subclasses: `RestApiTransmitFailedUnauthorizedException`, `RestApiTransmitFailedRedirectException`.
- `RestApiEmptyResponseException` — empty body while `ThrowErrorOnEmptyResponse` is `true`.
- `RestApiSerializationException<T>` / `RestApiDeserializationException<T>` — (de)serialization failures.
- `RestApiSoapFaultException` — SOAP faults, with `FaultCode`, `Reason` and details.
- `RestApiTimeoutException`, `RestApiSemaphoreOverflowTimeoutException`, `RestApiCancelledBeforeTransmitException`.

The wrapper's `ExceptionHandlePolicy` decides what happens on failures: `IgnoreAndReturnResponse`
(default) rethrows exceptions but returns the body of failed responses, `ReturnNull` returns `null`,
and `ThrowException` throws. See [docs/policies-and-error-handling.md](docs/policies-and-error-handling.md#error-handling).

## Timeouts and cancellation

Synchronous wrapper methods take a `TimeSpan timeout`. For asynchronous calls set
`CancellationContext`:

```csharp
using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
{
    CancellationContext = CancellationContext.CreateMergedCancellationContext(cancellationToken, TimeSpan.FromSeconds(15))
};
```

A deadline that elapses raises `RestApiTimeoutException`. If the caller's token is already cancelled when
the call reaches the transport, `RestApiCancelledBeforeTransmitException` is thrown and nothing is sent.

## Relay proxy headers

When `ProxyUrl` is set on the client, the request is sent to the proxy and the original target URL is
carried in a request header. By default that header is named `x-proxy`; long targets are split across
`x-proxy-segments-0`, `x-proxy-segments-1`, and so on. These headers are always omitted from the
logged request headers.

If your proxy expects a different prefix, set it once during startup, before the first proxied request:

```csharp
using RestApiCommunication.Constants;

RestApiProxyHeaderOptions.Prefix = "x-relay";
```

## Logging, cURL synthesis and masking

Every call produces a structured text capture (request and response blocks with time, URL, machine,
headers and body) through the `IHttpMessageInspector` supplied to `RestApiClient`. Sensitive values are
masked in headers, cookies, query strings and bodies. The HTML viewer synthesizes a replayable cURL
command from the logged request. `CacheLog` writes cache lookups in the same format.

See [docs/logging-and-masking.md](docs/logging-and-masking.md).

## HTML log viewer

```csharp
app.UseLogHtml(options =>
{
    options.PathPrefixes = ["/logs"];
});
```

The viewer remembers the chosen theme, font and wrap mode in the browser's `localStorage` under the
keys `restapi-log-theme`, `restapi-log-font` and `restapi-log-wrap`.

See [docs/html-log-viewer.md](docs/html-log-viewer.md).

## Testing and local development

```bash
dotnet build RestApiCommunication.slnx
dotnet test RestApiCommunication.slnx
```

The test project uses xUnit v3. `IHttpMessageInspector.CustomTransmitDelegate` /
`CustomTransmitDelegateAsync` let tests replace the network call with a stub.

## Detailed guides

- [Architecture](docs/architecture.md)
- [Serialization and content types](docs/serialization.md)
- [Policies and error handling](docs/policies-and-error-handling.md)
- [Logging, cURL synthesis and masking](docs/logging-and-masking.md)
- [HTML log viewer](docs/html-log-viewer.md)

## License

This project is licensed under the [Apache License 2.0](LICENSE).
