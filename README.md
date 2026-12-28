**Language:** English | [فارسی (Persian)](https://github.com/mehran-ghanizadeh/RestApiCommunication/blob/main/README.fa.md)

# RestApiCommunication

**RestApiCommunication** is a .NET 10 HTTP client library for calling REST, JSON, XML, SOAP, GraphQL,
form-urlencoded and query-string APIs. It wraps `HttpClient` with:

- **typed send helpers** that serialize a request object, send it, and deserialize the response in one call;
- **pluggable serialization** (Newtonsoft.Json for JSON, `XmlSerializer` for XML/SOAP, plus GraphQL,
  query-string, form-urlencoded and custom formats);
- **authentication helpers** (Basic, Bearer, custom-scheme tokens, username/password, network credentials,
  asynchronous bearer tokens);
- **response-handle policies** for retry, redirect following and token refresh on `401`;
- **request/response logging** through a small inspector interface, with **sensitive-value masking**;
- **cURL reproduction** of logged requests; and
- an **interactive HTML log viewer** (`UseLogHtml`) for ASP.NET Core.

The library has two API levels. Most applications derive a typed client from
`RestApiClientAbstractWrapper` and call the transmit helpers. When you need the raw status code, headers
or body, you can use `RestApiClient` with `RestApiRequest`/`RestApiResponse` directly.

## Contents

- [Why use RestApiCommunication?](#why-use-restapicommunication)
- [Feature matrix](#feature-matrix)
- [Requirements](#requirements)
- [Installation](#installation)
- [Project structure](#project-structure)
- [Core concepts](#core-concepts)
- [Quick start](#quick-start)
  - [1. Configure the JSON contract](#1-configure-the-json-contract)
  - [2. Derive a typed client](#2-derive-a-typed-client)
  - [3. Use the client](#3-use-the-client)
  - [4. Query strings, headers and per-call options](#4-query-strings-headers-and-per-call-options)
  - [5. Authentication, policies, timeouts and errors](#5-authentication-policies-timeouts-and-errors)
  - [Low-level API: `RestApiClient`, `RestApiRequest`, `RestApiResponse`](#low-level-api-restapiclient-restapirequest-restapiresponse)
- [Transmit helpers reference](#transmit-helpers-reference)
- [Transmit options reference](#transmit-options-reference)
- [Serialization and content types](#serialization-and-content-types)
- [Authentication reference](#authentication-reference)
- [Response-handle policies reference](#response-handle-policies-reference)
- [Exception-handle policies reference](#exception-handle-policies-reference)
- [Exception types](#exception-types)
- [Timeouts and cancellation](#timeouts-and-cancellation)
- [Relay proxy headers](#relay-proxy-headers)
- [Logging, cURL synthesis and masking](#logging-curl-synthesis-and-masking)
- [HTML log viewer](#html-log-viewer)
- [Testing](#testing)
- [NuGet package and releases](#nuget-package-and-releases)
- [Building and testing locally](#building-and-testing-locally)
- [Detailed guides](#detailed-guides)
- [License](#license)

## Why use RestApiCommunication?

Plain `HttpClient` is excellent at moving bytes, but every integration ends up re-implementing the same
surrounding concerns: choosing a serializer, attaching authentication, deciding what a non-2xx response
means, retrying transient failures, refreshing an expired token, following redirects, logging the exchange
without leaking secrets, and reproducing a failed call with cURL. RestApiCommunication packages those
concerns behind one consistent model:

| Concern | With plain `HttpClient` | With RestApiCommunication |
| --- | --- | --- |
| Serialization | Manual `JsonSerializer`/`XmlSerializer` calls per endpoint | One typed helper per format (`SendObjectAsJsonAsync`, `SendObjectAsXmlAsync`, ...) |
| Authentication | Build headers by hand | Authentication objects on the client or per call |
| Token expiry | Custom 401 handling | Default 401 policy refreshes the token and retries when opted in |
| Redirects | Handler-level `AllowAutoRedirect` | Policy-level control: follow, return or throw |
| Retries | Custom loops | `RestApiResponseHandlePolicyRetry` with a body/status condition |
| Error bodies | `EnsureSuccessStatusCode` throws | Exception-handle policy chooses: return body, return `null`, or throw |
| Logging | Custom `DelegatingHandler` | `IHttpMessageInspector` receives structured request/response captures |
| Secrets in logs | Easy to forget | Headers, cookies, query strings and bodies are masked |
| Reproducing calls | Manual | The HTML viewer synthesizes a cURL command from the capture |

## Feature matrix

| Area | Capabilities |
| --- | --- |
| HTTP methods | GET, POST, PUT, PATCH, DELETE, HEAD, OPTIONS, TRACE, COPY, MERGE, SEARCH (low level); GET, POST, PUT, PATCH, DELETE and DELETE-with-body (wrapper) |
| Request formats | JSON, XML, SOAP 1.1/1.2 envelope, GraphQL, `application/x-www-form-urlencoded`, query string, custom (`ISerializable`), raw `HttpContent` (multipart) |
| Response formats | JSON, JSON arrays (stream/regex variants), XML, SOAP envelope, GraphQL `data`, raw text |
| Authentication | Basic, Bearer, no-prefix token, custom-scheme token, username/password variants, network credentials (NTLM/Negotiate), async bearer token |
| Policies | Retry on condition, redirect follow/return/throw, 401 token refresh and retry, custom policies |
| Resilience | Per-call timeout, caller cancellation, watchdog that distinguishes caller cancellation from timeout, concurrency backstop |
| Observability | Structured text captures, `ReportedStatusResolver`, `CacheLog`, timing and transmission scopes |
| Security | Masking of passwords, tokens, API keys, cookies and card data in headers, URLs and bodies |
| Tooling | cURL synthesis, HTML log viewer with JSON/XML trees, themes, fonts and wrap control |
| Hosting | Any .NET 10 app; the log viewer middleware targets ASP.NET Core |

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
  <PackageReference Include="RestApiCommunication" Version="1.0.3" />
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
├── tests/RestApiCommunication.Tests/   xUnit v3 test suite
├── docs/                  English deep-dive guides
├── docs/fa/               Persian deep-dive guides
├── README.md              English documentation
└── README.fa.md           Persian documentation
```

## Core concepts

| Concept | Type | Role |
| --- | --- | --- |
| Typed client base | `RestApiClientAbstractWrapper` | Holds per-service settings (base URL, headers, authentication, policies, inspector) and exposes protected send methods |
| Transmit helpers | `TransmitExtensions` | Extension methods on the request object that serialize, call a send method and deserialize |
| Transmit options | `RestApiTransmitOptions`, `RestApiTransmitAsyncOptions` | Per-call settings and the send method (delegate) to use |
| Transport | `RestApiClient` | Builds the `HttpRequestMessage`, sends it through a pooled `HttpClient`, logs, applies response-handle policies |
| Request / response | `RestApiRequest`, `RestApiResponse` | Low-level message models |
| Logging seam | `IHttpMessageInspector` | Receives the formatted request and response captures |
| JSON contract | `RestApiJsonSettings` | Process-wide Newtonsoft.Json settings supplied by the host |

A typed call flows like this:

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

## Quick start

### 1. Configure the JSON contract

JSON serialization uses Newtonsoft.Json with settings that the host application supplies once through
`RestApiJsonSettings.Use`. The usual place is the static constructor of your client class, which the
runtime guarantees to run before the first instance is created:

```csharp
using Newtonsoft.Json;
using RestApiCommunication.Serializing;

RestApiJsonSettings.Use(new JsonSerializerSettings
{
    NullValueHandling = NullValueHandling.Ignore
});
```

If nothing ever calls `RestApiJsonSettings.Use`, the first JSON serialization throws an
`InvalidOperationException` instead of silently using Newtonsoft's defaults. The setting is
process-wide, so call it with the same settings object everywhere.

### 2. Derive a typed client

The send methods of `RestApiClientAbstractWrapper` (`GetDataAsync`, `PostDataAsync`, ...) are
`protected`, so an application exposes them through its own client class. The example below covers
GET, POST, PUT, PATCH and DELETE, a query string, and a per-call header:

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

### 3. Use the client

```csharp
var client = new OrdersClient("https://api.example.com/v1", token);

Order created = await client.CreateOrderAsync(new CreateOrderRequest { Sku = "ABC-1", Quantity = 2 }, Guid.NewGuid().ToString());
Order loaded  = await client.GetOrderAsync(created.Id);
Order patched = await client.PatchOrderAsync(created.Id, new PatchOrderRequest { Status = "paid" });
List<Order> open = await client.ListOrdersAsync(new OrderQuery { Status = "open", Page = 2 });
string deleted = await client.DeleteOrderAsync(created.Id);
```

Notes:

- `__SetEndPoint` sets the base URL. `AbsoluteUrl` returns a URL unchanged when it starts with
  `http`; otherwise it joins it to the base URL. Relative paths passed to the send methods are resolved
  the same way.
- Passing an instance method such as `PostDataAsync` to `new RestApiTransmitAsyncOptions(...)` lets the
  options recover the owning client, so the client's `ResponseHandlePolicyList` and execution context apply.
- `dummy` is the wrapper's shared `DummySerializable`, used for requests that have no body.
- Synchronous twins exist for every helper (`SendObjectAsJson`, `GetData`, `PostData`, ...). The
  synchronous send methods and helpers take the timeout as a `TimeSpan` argument.
- `DeleteDataAsync` treats its content like GET: a non-empty value becomes the query string. Use
  `DeleteDataWithBodyAsync` when a DELETE must carry a body.

### 4. Query strings, headers and per-call options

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

Header precedence for a wrapper request is: `Accept-Encoding: gzip, deflate` (added automatically),
then `CustomRequestHeaders`, then `AdditionalRequestHeaders`, then the authentication header.

### 5. Authentication, policies, timeouts and errors

A client that logs in with client credentials, refreshes its token on `401`, retries transient errors and
throws on failures:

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

### Low-level API: `RestApiClient`, `RestApiRequest`, `RestApiResponse`

When you need the status code and headers, or want to send a raw body, use `RestApiClient` directly.
It never applies the wrapper's status check or exception-handle policy, so every status is returned to you:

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

Multipart upload with custom `HttpContent`:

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

Cookies and request hooks:

```csharp
var request = new RestApiRequest { Url = "https://api.example.com/v1/session" };
request.Cookies.Add(new RestApiCookie("session", "abc123"));
request.OnBeforeRequest = message => Console.WriteLine($"Sending {message.Method} {message.RequestUri}");
request.OnAfterResponse = message => Console.WriteLine($"Received {(int)message.StatusCode}");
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

## Transmit helpers reference

All helpers are extension methods in `RestApiCommunication.Extensions.TransmitExtensions`. Each one clones
the transmit options and overrides the serializer and content type, so the options object you pass in is
not mutated.

| Helper (async form) | Sync form takes | Request | Response deserialized as |
| --- | --- | --- | --- |
| `SendObjectAsJsonAsync<TIn, TOut>` | `timeout` | JSON (`application/json`) | JSON |
| `SendObjectAsJsonTextAsync<TIn, TOut>` | `timeout` | JSON (`text/json`) | JSON |
| `SendObjectAsXmlAsync<TIn, TOut>` | `timeout` | XML (`application/xml`) | XML |
| `SendObjectAsXmlTextAsync<TIn, TOut>` | `timeout` | XML (`text/xml`) | XML |
| `SendObjectAsSoapMessageAsync<TIn, TOut>` | `timeout` | SOAP envelope | `RestApiResponseSoapEnvelope<TOut>` |
| `SendObjectAsSoapContentAsync<TIn, TOut>` | `timeout` | SOAP envelope | `TOut` |
| `SendObjectAsGraphQLAsync<TIn, TOut>` | `timeout` | GraphQL JSON body | `data` of the GraphQL response |
| `SendObjectAsFormUrlEncodedReceiveAsJsonAsync<TIn, TOut>` | `timeout` | form-urlencoded | JSON |
| `SendObjectAsQueryStringReceiveAsJsonAsync<TIn, TOut>` | `timeout` | query string | JSON |
| `SendObjectAsQueryStringReceiveAsJsonTextAsync<TIn, TOut>` | `timeout` | query string | JSON (`text/json` accept) |
| `SendObjectAsQueryStringReceiveAsPlainTextAsync<TIn>` | `timeout` | query string | raw `string` |
| `SendDummyReceiveAsJsonAsync<TOut>` | `timeout` | none (`DummySerializable`) | JSON |
| `SendObjectAsync<TIn, TOut>` | `timeout` | as configured on the options | as configured on the options |
| `ReceiveAsWrappedTypedResponseAsync<TIn, TOut>` | `timeout` | via the supplied transmit delegate | `RestApiTypedResponseWrapper<TOut>` |

`TIn` and `TOut` must be reference types (`where T : class`). Synchronous forms have the signature
`helper(this TInput request, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)`.

Wrapper send methods that the helpers (or your own code) can target:

| Method | HTTP verb | Notes |
| --- | --- | --- |
| `GetData` / `GetDataAsync` | GET | Content becomes the query string |
| `PostData` / `PostDataAsync` | POST | Content is the body |
| `PutData` / `PutDataAsync` | PUT | Content is the body |
| `PatchData` / `PatchDataAsync` | PATCH | Content is the body |
| `DeleteData` / `DeleteDataAsync` | DELETE | Content becomes the query string |
| `DeleteDataWithBodyAsync` | DELETE | Content is sent as the body (async only) |
| `PostMultipart`, `PutMultipart`, `PatchMultipart` (+ `Async`) | POST, PUT, PATCH | Take an `HttpContent` |

## Transmit options reference

`RestApiTransmitOptions` (synchronous) and `RestApiTransmitAsyncOptions` (asynchronous) derive from
`RestApiBaseTransmitOptions` and implement `IRestApiTransmitOptions`.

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
| `ResponseEncoding` | `null` | Force the encoding used to decode the response body (see the gotcha below) |
| `SoapOptions` | `null` | SOAP version, action, headers and envelope options |
| `SslProtocolType` | default | TLS protocol selection (see the gotcha below) |
| `CompletionOption` | `ResponseContentRead` | `ResponseHeadersRead` skips reading the body |
| `LogResponseBodyOnlyOnFailure` | `false` | Omit successful response bodies from the log |
| `UnescapeCharactersInLog` | `true` | Unescape the logged body |
| `ReportedStatusResolver` | `null` | Report a different status to the message inspector based on the body |
| `CancellationContext` | `null` | Timeout and cancellation token (`CancellationContext`) |
| `CustomActionBeforeSerialization`, `CustomActionAfterSerialization`, `CustomActionBeforeDeserialization`, `CustomActionAfterDeserialization` | `null` | Hooks around (de)serialization |
| `CustomValidatorAfterSerialization`, `CustomValidatorBeforeDeserialization` | `null` | Validation hooks on the serialized request / raw response |
| `AbstractWrapper` | recovered from the delegate | The owning client |

```csharp
using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
{
    CancellationContext = CancellationContext.CreateMergedCancellationContext(cancellationToken, TimeSpan.FromSeconds(30)),
    ThrowErrorOnEmptyResponse = false,
    ExceptionHandlePolicy = RestApiExceptionHandlePolicy.ThrowException
};
options.AdditionalRequestHeaders.Add(new RestApiHeader("X-Correlation-Id", correlationId));
```

- `RestApiTransmitOptions` and `RestApiTransmitAsyncOptions` are `IDisposable` because they may own a
  `CancellationContext`; create them with `using`.
- **Clone gotcha:** the format-specific helpers clone the options, and the clone copies most members but
  **not** `ResponseEncoding` or `SslProtocolType`. If you need either, call the base
  `SendObjectAsync`/`SendObject` with options whose `Serializer`/`Deserializer` you set yourself,
  or use the low-level `RestApiClient`.
- `ResponseHandlePolicyList` is shared by reference between an options object and its clones, and a retry
  re-executes with the same list, so policy counters are shared across the attempts of one call.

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

Full details and samples: [docs/serialization.md](https://github.com/mehran-ghanizadeh/RestApiCommunication/blob/main/docs/serialization.md).

## Authentication reference

Set `Authentication` on the client (all calls) or on the transmit options (one call). All types live in
`RestApiCommunication.Model.Authentication`.

| Type | Result |
| --- | --- |
| `RestApiBasicUserNamePasswordAuthentication(userName, password)` | `Authorization: Basic base64(user:password)` |
| `RestApiBearerUserNamePasswordAuthentication(userName, password)` | `Authorization: Bearer base64(user:password)` |
| `RestApiCustomNameUserNamePasswordAuthentication(userName, password, customName)` | `Authorization: <customName> base64(user:password)` |
| `RestApiBasicAccessTokenAuthentication(token)` or `(delegate)` | `Authorization: Basic <token>` |
| `RestApiBearerAccessTokenAuthentication(token)` or `(delegate)` | `Authorization: Bearer <token>` |
| `RestApiNoPrefixAccessTokenAuthentication(token)` or `(delegate)` | `Authorization: <token>` |
| `RestApiCustomNameAccessTokenAuthentication(token, customName)` or `(delegate, customName)` | `Authorization: <customName> <token>` |
| `RestApiAsyncBearerAccessTokenAuthentication(asyncDelegate)` | `Authorization: Bearer <token>` (async calls only) |
| `RestApiNetworkCredentialAuthentication(userName, password, domain)` | Handler credentials (for example NTLM/Negotiate), no header |

```csharp
Authentication = new RestApiBasicUserNamePasswordAuthentication("user", "password");
Authentication = new RestApiBearerAccessTokenAuthentication(token);
Authentication = new RestApiBearerAccessTokenAuthentication(force => new RestApiAccessToken { Token = tokenStore.Get(force) });
Authentication = new RestApiNoPrefixAccessTokenAuthentication(token);
Authentication = new RestApiCustomNameAccessTokenAuthentication(token, "Token");
Authentication = new RestApiNetworkCredentialAuthentication("user", "password", "DOMAIN");
```

`RestApiAsyncBearerAccessTokenAuthentication` takes an asynchronous token delegate and works with the
asynchronous transmit methods only. See [docs/policies-and-error-handling.md](https://github.com/mehran-ghanizadeh/RestApiCommunication/blob/main/docs/policies-and-error-handling.md#authentication).

## Response-handle policies reference

After every response, the policies in `ResponseHandlePolicyList` run in list order. By default the list
contains:

1. `RestApiResponseHandlePolicyUnauthorizedAccess.GetTokenAndRetryDefaultSettings` — on `401`, refresh
   the token through the authentication delegate and retry (5 retries, 5 s apart), when the request uses a
   token authentication with `RetryIfUnauthorizedAccessPolicyDefined = true`.
2. `RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings` — on `302`/`307`, follow the
   `Location` header (up to 3 times). `AllowAutoRedirect` on `RestApiClientOptions` is `false` by
   default, so redirects reach this policy.

| Policy | Factory / instance | Default trigger |
| --- | --- | --- |
| Retry | `RestApiResponseHandlePolicyRetry.RetryIfEmptyDefaultSettings` | empty body; 5 retries, 5 s apart |
| Retry | `RestApiResponseHandlePolicyRetry.RetryIfEmpty(retryCount, delay, httpStatusCodes, customActionToRunBeforeRetry)` | empty body or listed status |
| Retry | `RestApiResponseHandlePolicyRetry.RetryIfCondition(retryCount, delay, customValidator, httpStatusCodes, customActionToRunBeforeRetry)` | validator returns `true` or listed status |
| Redirect | `RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings` | `302`/`307`; follow up to 3 times |
| Redirect | `RestApiResponseHandlePolicyRedirect.ApplyRedirection(retryCount)` | `302`/`307`; follow up to `retryCount` times |
| Redirect | `RestApiResponseHandlePolicyRedirect.IgnoreAndReturnResponse` | `302`/`307`; return as-is |
| Redirect | `RestApiResponseHandlePolicyRedirect.ThrowException` | `302`/`307`; throw |
| Unauthorized | `RestApiResponseHandlePolicyUnauthorizedAccess.GetTokenAndRetryDefaultSettings` | `401`; refresh and retry, 5 times, 5 s apart |
| Unauthorized | `RestApiResponseHandlePolicyUnauthorizedAccess.GetTokenAndRetry(retryCount, delay)` | `401`; custom limits |
| Unauthorized | `RestApiResponseHandlePolicyUnauthorizedAccess.IgnoreAndReturnResponse` | `401`; return as-is |
| Unauthorized | `RestApiResponseHandlePolicyUnauthorizedAccess.ThrowException` | `401`; throw |

```csharp
using var options = new RestApiTransmitAsyncOptions(GetDataAsync);
options.ResponseHandlePolicyList.Add(
    RestApiResponseHandlePolicyRetry.RetryIfCondition(
        retryCount: 3,
        delay: TimeSpan.FromSeconds(2),
        customValidator: body => body.Contains("\"status\":\"pending\"")));
```

See [docs/policies-and-error-handling.md](https://github.com/mehran-ghanizadeh/RestApiCommunication/blob/main/docs/policies-and-error-handling.md).

## Exception-handle policies reference

`RestApiExceptionHandlePolicy` (namespace `RestApiCommunication.Exceptions.ExceptionHandlePolicy`) decides
what the wrapper does when the transport throws a non-library exception or returns a failed response. A
response is "failed" when its status is anything other than `200 OK`, `201 Created` or `202 Accepted`.

| Policy | On exception | On failed response |
| --- | --- | --- |
| `RestApiExceptionHandlePolicy.IgnoreAndReturnResponse` (default) | rethrows | returns the response body |
| `new RestApiExceptionHandlePolicyIgnoreAndReturnResponse([status codes])` | rethrows | throws `RestApiTransmitFailedException` for the listed codes, otherwise returns the body |
| `RestApiExceptionHandlePolicy.ReturnNull` | returns `null` | returns `null` |
| `RestApiExceptionHandlePolicy.ThrowException` | rethrows | throws `RestApiTransmitFailedException`, or `RestApiSoapFaultException` for a SOAP fault |

Exceptions that derive from `RestApiException` (timeouts, empty responses, transmit failures,
(de)serialization errors) propagate from the wrapper regardless of the exception-handle policy.

## Exception types

| Exception | Derives from | Thrown when | Useful members |
| --- | --- | --- | --- |
| `RestApiException` | `Exception` | Base class for library exceptions | |
| `RestApiTransmitFailedException` | `RestApiException` | A failed response and a policy that throws | `StatusCode`, `Content`, `Target` |
| `RestApiTransmitFailedUnauthorizedException` | `RestApiTransmitFailedException` | 401 policy throws, or retry/redirect budget exhausted | `Content` |
| `RestApiTransmitFailedRedirectException` | `RestApiTransmitFailedException` | Redirect throw policy (synchronous path) | `Content` |
| `RestApiEmptyResponseException` | `RestApiException` | Empty body with `ThrowErrorOnEmptyResponse = true` | `RawRequest` |
| `RestApiSerializationException<T>` | `RestApiException` | Request serialization failed | |
| `RestApiDeserializationException<T>` | `RestApiException` | Response deserialization failed | `Content` |
| `RestApiSoapFaultException` | `RestApiDeserializationException<object>` | SOAP fault in the response | `FaultCode`, `SubCode`, `Reason`, `FaultActor`, `AdditionalDetails` |
| `RestApiTimeoutException` | `RestApiException` | The deadline elapsed | `CallerCancelled` |
| `RestApiSemaphoreOverflowTimeoutException` | `RestApiTimeoutException` | Timeout while waiting for concurrency capacity | |
| `RestApiCancelledBeforeTransmitException` | `RestApiTimeoutException` | Caller's token already cancelled before sending | |

The message of `RestApiTransmitFailedException` includes the status, the target and a masked, single-line
snippet of the body (up to 512 characters); `Content` holds the full body.

## Timeouts and cancellation

Synchronous wrapper methods take a `TimeSpan timeout`. For asynchronous calls set
`CancellationContext`:

```csharp
using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
{
    CancellationContext = CancellationContext.CreateMergedCancellationContext(cancellationToken, TimeSpan.FromSeconds(15))
};
```

- `CancellationContext.FromTimeout(timeout)` — deadline only.
- `new CancellationContext(token, timeout)` — caller token linked with an optional deadline.
- `CancellationContext.CreateMergedCancellationContext(callerToken, timeout)` — picks the right combination;
  a `null` or non-positive timeout means "caller token only".
- When no timeout is configured anywhere, the transport falls back to 180 seconds.

A deadline that elapses raises `RestApiTimeoutException`. If the caller's token is already cancelled when
the call reaches the transport, `RestApiCancelledBeforeTransmitException` is thrown and nothing is sent.
If the caller cancels while the request is in flight, the timeout exception has `CallerCancelled = true`.

## Relay proxy headers

When `ProxyUrl` is set on the client, the request is sent to the proxy and the original target URL is
carried in a request header (URL-encoded). By default that header is named `x-proxy`; targets longer than
200 characters are split across `x-proxy-segments-0`, `x-proxy-segments-1`, and so on. These headers are
always omitted from the logged request headers. In the capture, the logged URL is the original target
prefixed with `~ `.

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

If your proxy expects a different prefix, set it once during startup, before the first proxied request:

```csharp
using RestApiCommunication.Constants;

RestApiProxyHeaderOptions.Prefix = "x-relay";
```

`RestApiProxyHeaderOptions.DefaultPrefix` is `"x-proxy"`. Setting an empty prefix throws
`ArgumentException`.

## Logging, cURL synthesis and masking

Every call produces a structured text capture (request and response blocks with time, URL, machine,
headers and body) through the `IHttpMessageInspector` supplied to `RestApiClient`. Sensitive values are
masked in headers, cookies, query strings and bodies. The HTML viewer synthesizes a replayable cURL
command from the logged request. `CacheLog` writes cache lookups in the same format.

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

See [docs/logging-and-masking.md](https://github.com/mehran-ghanizadeh/RestApiCommunication/blob/main/docs/logging-and-masking.md).

## HTML log viewer

```csharp
var builder = WebApplication.CreateBuilder();
var app = builder.Build();

app.UseLogHtml(options =>
{
    options.PathPrefixes = ["/logs"];
});

app.Run();
```

The middleware turns plain-text captures served as `text/plain` into a self-contained HTML page with
collapsible transactions, JSON/XML trees, a synthesized cURL command per request, and theme, font and
wrap controls. It remembers the chosen theme, font and wrap mode in the browser's `localStorage` under the
keys `restapi-log-theme`, `restapi-log-font` and `restapi-log-wrap`. Append `?raw` to get the
original text.

See [docs/html-log-viewer.md](https://github.com/mehran-ghanizadeh/RestApiCommunication/blob/main/docs/html-log-viewer.md).

## Testing

`IHttpMessageInspector.CustomTransmitDelegate` / `CustomTransmitDelegateAsync` let tests replace the
network call with a stub, so client logic can be tested without a server:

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

Assign the stub inspector to the wrapper's `MessageInspector` (it has a protected setter, so expose it
through a test subclass or set it in the constructor).

## NuGet package and releases

The package is published to NuGet.org by the GitHub Actions workflow
[`.github/workflows/publish-nuget.yml`](https://github.com/mehran-ghanizadeh/RestApiCommunication/blob/main/.github/workflows/publish-nuget.yml):

- It runs when a tag matching `v*` is pushed, or manually through **workflow_dispatch** with an optional
  `version` input.
- It restores, builds (`Release`) and runs the test suite; a failing build or test stops the release.
- The package version is the `version` input if given, otherwise the tag name without the leading `v`,
  otherwise the `<Version>` in `src/RestApiCommunication/RestApiCommunication.csproj`.
- It packs the library (including this README and the `LICENSE`) and pushes the `.nupkg` and symbol
  package to `https://api.nuget.org/v3/index.json` using the `NUGET_API_KEY` repository secret, with
  `--skip-duplicate`.

To release a new version, update `<Version>` if needed, then push a tag:

```bash
git tag v1.0.1
git push origin v1.0.1
```

## Building and testing locally

```bash
dotnet build RestApiCommunication.slnx
dotnet test RestApiCommunication.slnx
dotnet pack src/RestApiCommunication/RestApiCommunication.csproj -c Release
```

The test project uses xUnit v3.

## Detailed guides

- [Architecture](https://github.com/mehran-ghanizadeh/RestApiCommunication/blob/main/docs/architecture.md) — layers, the wrapper, the transport, request/response models, scopes.
- [Serialization and content types](https://github.com/mehran-ghanizadeh/RestApiCommunication/blob/main/docs/serialization.md) — JSON, XML, SOAP, GraphQL, form, query string, raw content.
- [Policies and error handling](https://github.com/mehran-ghanizadeh/RestApiCommunication/blob/main/docs/policies-and-error-handling.md) — authentication, retry, redirect, 401, exception policies, timeouts.
- [Logging, cURL synthesis and masking](https://github.com/mehran-ghanizadeh/RestApiCommunication/blob/main/docs/logging-and-masking.md) — inspectors, capture format, masking, cURL, `CacheLog`.
- [HTML log viewer](https://github.com/mehran-ghanizadeh/RestApiCommunication/blob/main/docs/html-log-viewer.md) — middleware, options, rendering, browser preferences.

Persian versions: [README.fa.md](https://github.com/mehran-ghanizadeh/RestApiCommunication/blob/main/README.fa.md).

## License

This project is licensed under the [Apache License 2.0](https://github.com/mehran-ghanizadeh/RestApiCommunication/blob/main/LICENSE).
