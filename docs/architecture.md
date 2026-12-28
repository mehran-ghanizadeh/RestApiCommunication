**Language:** English | [فارسی (Persian)](fa/architecture.md) · [Back to README](../README.md)

# Architecture

This guide explains how RestApiCommunication is put together: the layers a call passes through, what each
layer owns, how `HttpClient` instances are pooled, and which extension points exist.

## Contents

- [Layers](#layers)
- [Lifecycle of a typed call](#lifecycle-of-a-typed-call)
- [High-level API: `RestApiClientAbstractWrapper`](#high-level-api-restapiclientabstractwrapper)
  - [Members](#members)
  - [Send methods](#send-methods)
  - [URL resolution](#url-resolution)
  - [Execution context: `RestApiClientAbstractWrapper<TContext>`](#execution-context-restapiclientabstractwrappertcontext)
- [Transmit options and delegates](#transmit-options-and-delegates)
- [Low-level API: `RestApiClient`](#low-level-api-restapiclient)
  - [`RestApiClientOptions`](#restapiclientoptions)
  - [`HttpClient` pooling](#httpclient-pooling)
  - [Timeouts, cancellation and the watchdog](#timeouts-cancellation-and-the-watchdog)
- [Request and response models](#request-and-response-models)
- [Relay proxy routing](#relay-proxy-routing)
- [Observation scopes](#observation-scopes)
- [Extension points](#extension-points)
- [Design notes and gotchas](#design-notes-and-gotchas)

## Layers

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

Each layer has one job:

| Layer | Responsibility | Does *not* do |
| --- | --- | --- |
| Transmit helpers | Choose serializer/content type, serialize, deserialize | Send bytes, decide status meaning |
| Wrapper | Base URL, default headers, authentication, client options, status check, exception-handle policy | Parse bodies |
| `RestApiClient` | Build the HTTP message, send, log, apply response-handle policies, empty-body check | Interpret application-level failures |
| `RestApiHttpClientFactory` | Pool `HttpClient`/handler instances by transport settings | Per-request timeouts (the helper owns them) |
| `IHttpMessageInspector` | Receive formatted captures; optionally stub the transport | Format the captures (the library does) |

## Lifecycle of a typed call

1. **Helper clones the options.** `SendObjectAsJsonAsync` (and the other format helpers) clones the
   transmit options and sets `Serializer`, `Deserializer`, `RequestContentType` and
   `ResponseContentType` for that format.
2. **Serialization.** `RestApiSerializeHelper.Serialize` runs `CustomActionBeforeSerialization`, then the
   serializer selected by `Serializer`. A failure throws `RestApiSerializationException<T>` unless
   `ThrowErrorOnSerializationError` is `false`.
3. **Transmit delegate.** The serialized text is passed to `TransmitAsync` (or `Transmit` with the
   timeout), which is the wrapper send method you passed when constructing the options. If that method
   belongs to a `RestApiClientAbstractWrapper<TContext>`, the call runs inside its execution context.
4. **Wrapper prepares the call.** For asynchronous calls, a token that is already cancelled throws
   `RestApiCancelledBeforeTransmitException` before anything is built. The URL is resolved with
   `AbsoluteUrl`. `GetClientParameters` builds the `RestApiRequest` (URL, content, content type,
   accept type, encoding, authentication, headers) and the `RestApiClientOptions` (decompression,
   TLS, certificate validation, masking switches, proxy, pool key).
5. **Transport.** `RestApiClient` converts the request to an `HttpRequestMessage`, applies the relay
   proxy if configured, writes the request capture to the inspector, sends through the pooled
   `HttpClient`, decodes the body once, and writes the response capture.
6. **Response-handle policies.** Each policy in `ResponseHandlePolicyList` sees the response in list
   order and may re-send the request (retry, redirect, token refresh).
7. **Empty-body check and hooks.** An empty body throws `RestApiEmptyResponseException` when
   `ThrowErrorOnEmptyResponse` is `true`. Then `CustomValidatorBeforeDeserialization` and
   `CustomActionBeforeDeserialization` run.
8. **Wrapper status check.** `HandleResponse` treats any status other than `200`, `201` or `202` as
   failed, calls `LogCustomException`, and asks the `ExceptionHandlePolicy` what to do. The raw body
   text is returned.
9. **Deserialization.** `RestApiSerializeHelper.Deserialize<TOutput>` parses the text. Failures throw
   `RestApiDeserializationException<T>` unless `ThrowErrorOnDeserializationError` is `false`.

Exceptions that are not `RestApiException`s and escape the transport are passed to
`LogException` and then to `ExceptionHandlePolicy.HandleException`.

## High-level API: `RestApiClientAbstractWrapper`

`RestApiClientAbstractWrapper` is the base class application clients derive from. It owns the
per-service settings and the protected send methods.

### Members

| Member | Visibility | Default | Description |
| --- | --- | --- | --- |
| `__SetEndPoint(string)` | protected | — | Sets the base URL used by `AbsoluteUrl` |
| `AbsoluteUrl(string urlChunk, params string[] args)` | public virtual | — | Returns absolute URLs unchanged; joins relative ones to the base URL; formats with `args` only when arguments are passed |
| `CustomRequestHeaders` | protected | empty | Headers added to every request of this client |
| `Authentication` | protected | `null` | Authentication used when the transmit options do not set their own |
| `Encoding` | protected | UTF-8 | Request body encoding |
| `ResponseHandlePolicyList` | public | empty | Policies appended to every transmit options object created for this client |
| `MessageInspector` | public virtual | `RestApiDummyMessageInspector` | Logging/inspection seam |
| `ProxyUrl` | public | `null` | Relay proxy address (see [Relay proxy routing](#relay-proxy-routing)) |
| `CustomUniqueKey` | public | `null` | Part of the pooled `HttpClient` key |
| `IgnoreSslCertificateValidation` | public | `false` | Per-client TLS validation bypass |
| `SkipBodyMasking` | protected | `false` | Per-client opt-out from body masking in the log |
| `LogResponseBodyOnlyOnFailure` | protected | `false` | Omit successful response bodies from the log |
| `LogException` | public virtual | no-op | Called for non-library exceptions that escape the transport |
| `LogCustomException` | public virtual | no-op | Called for responses whose status is not 200/201/202 |
| `Initialize()` | protected virtual | no-op | Hook for derived classes |
| `dummy` | protected static | `DummySerializable` | Shared empty request object |

### Send methods

| Method | Verb | Content handling |
| --- | --- | --- |
| `GetData(content, url, timeout, options)` / `GetDataAsync(content, url, options)` | GET | appended as query string |
| `PostData` / `PostDataAsync` | POST | body |
| `PutData` / `PutDataAsync` | PUT | body |
| `PatchData` / `PatchDataAsync` | PATCH | body |
| `DeleteData` / `DeleteDataAsync` | DELETE | appended as query string |
| `DeleteDataWithBodyAsync(content, url, options)` | DELETE | body (async only) |
| `PostMultipart`, `PutMultipart`, `PatchMultipart` (+ `Async`) | POST, PUT, PATCH | an `HttpContent`, sent as-is |

Synchronous send methods take a `TimeSpan timeout` and store it in the options'
`CancellationContext`. Asynchronous send methods use whatever `CancellationContext` the options carry.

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

### URL resolution

`AbsoluteUrl` trims whitespace and then:

- returns the base URL when the chunk is empty;
- returns the chunk unchanged when it starts with `http` (ordinal, case-insensitive);
- otherwise joins base URL and chunk with exactly one `/`.

`string.Format` is applied only when format arguments are passed, so URLs containing `{` or `}`
(for example JSON in a query string) are safe.

```csharp
// inside a wrapper whose base URL is "https://api.example.com/v1/"
AbsoluteUrl("orders");                      // https://api.example.com/v1/orders
AbsoluteUrl("https://other.example.com/x"); // https://other.example.com/x
AbsoluteUrl("orders/{0}", "42");            // https://api.example.com/v1/orders/42
```

### Execution context: `RestApiClientAbstractWrapper<TContext>`

`RestApiClientAbstractWrapper<TContext>` adds an `ExecutionContext` (`RestApiInterceptionContext<TContext>`)
and implements `IExecutionContextAccessor`. When the transmit delegate belongs to such a wrapper, the
transmit runs inside that context: the factory creates a `TContext`, `BeforeInterception` runs, the
transmit executes, `AfterInterception` runs, and the context is disposed. If
`DisposableContextFactory` is `null`, the transmit runs directly.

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

Use this for ambient state that must surround every call of a client, such as a correlation scope, a
unit of work or a timing measurement. `IExecutionContext` and `IExecutionContextAccessor` live in
`RestApiCommunication.Interfaces`.

## Transmit options and delegates

The transmit options are the link between a helper and a send method:

- `RestApiTransmitOptions(RestApiTransmitDelegate transmit, RestApiClientAbstractWrapper abstractWrapper = null)`
- `RestApiTransmitAsyncOptions(RestApiTransmitDelegateAsync transmitAsync, RestApiClientAbstractWrapper abstractWrapper = null)`

When `abstractWrapper` is omitted, the options recover the owning wrapper from the delegate's
`Target`, which is why `new RestApiTransmitAsyncOptions(PostDataAsync)` picks up the client's
`ResponseHandlePolicyList`. If you pass a lambda instead of an instance method, the wrapper cannot be
recovered and its policies are not appended.

The delegate types (namespace `RestApiCommunication.Model.Delegates`):

| Delegate | Signature |
| --- | --- |
| `RestApiTransmitDelegate` | `string (string requestContent, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)` |
| `RestApiTransmitDelegateAsync` | `Task<string> (string requestContent, string url, RestApiTransmitAsyncOptions transmitOptions)` |
| `RestApiTransmitDelegate<TInput, TOutput>` | typed helper signature used by `ReceiveAsWrappedTypedResponse` |
| `RestApiTransmitDelegateAsync<TInput, TOutput>` | typed helper signature used by `ReceiveAsWrappedTypedResponseAsync` |

## Low-level API: `RestApiClient`

```text
public class RestApiClient : IDisposable
{
    public RestApiClient(RestApiClientOptions options, IHttpMessageInspector messageInspector);
    public RestApiClientOptions Options { get; }
    public RestApiResponse Execute(RestApiRequest request, RestApiTransmitOptions? transmitOptions, RestApiMethod method);
    public Task<RestApiResponse> ExecuteAsync(RestApiRequest request, RestApiTransmitAsyncOptions? transmitOptions, RestApiMethod method);
}
```

The extension methods in `RestApiClientExtensions` call `Execute`/`ExecuteAsync` with a fixed
`RestApiMethod`: `Get`, `Post`, `Put`, `Patch`, `Delete`, `Head`, `Options`, `Trace`, `Copy`,
`Merge`, `Search` and their `Async` twins.

Inside `Execute`/`ExecuteAsync`:

1. `CustomActionAfterSerialization` and `CustomValidatorAfterSerialization` run on the request.
2. The request is converted to an `HttpRequestMessage`. Authentication headers are added (asynchronously
   on the async path, which is what allows `RestApiAsyncBearerAccessTokenAuthentication`).
3. The request capture is written through `BeforeSendRequest`/`BeforeSendRequestAsync`.
4. The request is sent — through `CustomTransmitDelegate`/`CustomTransmitDelegateAsync` when set,
   otherwise through the pooled `HttpClient`.
5. The body is decoded once (unless `CompletionOption` is `ResponseHeadersRead`) and shared by the log
   and the returned `RestApiResponse`.
6. The response capture is written through `AfterReceiveReply`/`AfterReceiveReplyAsync`, with the status
   possibly reclassified by `ReportedStatusResolver`.
7. Response-handle policies run.
8. The empty-body check runs.
9. If anything throws, an `Exception :: ...` capture is written to the inspector and the exception is rethrown.

### `RestApiClientOptions`

`RestApiClientOptions` is built from the transmit options and controls the handler:

| Property | Default | Description |
| --- | --- | --- |
| `AutomaticDecompression` | `None` (the wrapper sets `GZip \| Deflate`) | Response decompression |
| `SslProtocols` | `None` (system default) | TLS versions |
| `IgnoreSslCertificateValidation` | `false` | Accept any server certificate |
| `AllowAutoRedirect` | `false` | Let `HttpClient` follow redirects itself |
| `Encoding` | `null` | Request encoding |
| `SkipBodyMasking` | `false` | Per-call masking opt-out |
| `ProxyUrl` | empty | Relay proxy address |
| `CustomUniqueKey` | empty | Pool key component |
| `TimeOut`, `CancellationToken` | from the transmit options | Deadline and cancellation |
| `ResponseHandlePolicyList` | `null` | Not used by the transport; policies are read from the transmit options |

### `HttpClient` pooling

`HttpClient` instances are pooled by `RestApiHttpClientFactory.CreateClient`. The pool key includes
every option that shapes the handler (decompression, TLS, certificate validation, redirect and network
credential identity) plus `CustomUniqueKey`, so clients with different transport settings never share a
handler. Pooled clients have `Timeout = Timeout.InfiniteTimeSpan`; deadlines are enforced per request.

Because handlers are long-lived, DNS changes are not picked up by connection reuse alone. Use
`CustomUniqueKey` to isolate a service that needs its own handler.

### Timeouts, cancellation and the watchdog

`RestApiClientHelper.SendWithTimeoutAndCancellationAsync` enforces the deadline:

- The effective timeout is the transmit options' timeout, else the client options' timeout, else
  **180 seconds**.
- A linked cancellation source combines the caller token and the timeout.
- A concurrency semaphore (4000 permits) is a backstop against unbounded queueing; waiting longer than the
  timeout raises `RestApiSemaphoreOverflowTimeoutException`.
- A watchdog races the send. When the deadline wins, the failure becomes `RestApiTimeoutException`; if the
  caller's token was cancelled well before the deadline, `CallerCancelled` is `true`.

## Request and response models

`RestApiRequest` (derives from `RestApiMessage`):

| Property | Default | Description |
| --- | --- | --- |
| `Url` | `null` | Absolute URL (or relative when a proxy is configured) |
| `Method` | `Get` | `RestApiMethod`; the execute methods override it with the method argument |
| `ContentType` | `None` | `RestApiContentType` of the body |
| `AcceptContentType` | `Any` (`*/*`) | `Accept` header |
| `Content` | `null` | Body text; for GET, DELETE and HEAD it is appended as the query string |
| `CustomHttpContent` | `null` | Arbitrary `HttpContent`, sent as-is |
| `Headers` | empty | `RestApiHeaderCollection` |
| `Cookies` | empty | `List<RestApiCookie>`, sent as `Cookie` headers |
| `Authentication` | `null` | `RestApiAuthentication` |
| `Encoding` | `null` | Body encoding |
| `OnBeforeRequest`, `OnAfterResponse` | `null` | Callbacks on the raw `HttpRequestMessage` / `HttpResponseMessage` |

`RestApiResponse` (derives from `RestApiMessage`): `StatusCode`, `IsSuccessStatusCode`, `Content`,
`ContentLength`, `Encoding`, `Headers` (response and content headers) and `RequestTarget`
(method, scheme, host and path of the request, without the query string).

A `Content-Type` header placed in `Headers` overrides the request's `ContentType`. Headers with an
empty name or value are skipped.

Header helpers: `AddHeader`, `AddOrUpdateHeader`, `AddHeaders`, `AddOrUpdateHeaders`. Typed header
classes: `RestApiHeaderContentType`, `RestApiHeaderUserAgent`, `RestApiHeaderSoapAction`,
`RestApiHeaderXAuthToken`, `RestApiHeaderAcceptEncoding` (`Default` = `gzip, deflate`).

`RestApiCookie` has `Name`, `Value`, `Path`, `Domain`, `Expires`, `HttpOnly`, `Secure` and
more, plus `Parse(setCookieHeader)`, which the redirect policy uses.

## Relay proxy routing

When `RestApiClientOptions.ProxyUrl` is set (from the wrapper's `ProxyUrl`):

1. The real request URL (including any query string) is URL-encoded.
2. If the encoded value is at most 200 characters, it is sent in the header named by
   `RestApiProxyHeaderOptions.Prefix` (default `x-proxy`).
3. Otherwise it is split into 200-character chunks sent as `{prefix}-segments-0`, `{prefix}-segments-1`, ...
4. `RequestUri` is replaced with `ProxyUrl`.

The relay proxy reads the header, decodes the target and forwards the request. Headers that start with the
prefix are left out of the request capture, and the logged URL is the original target prefixed with `~ `.

## Observation scopes

- `RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true)` — marks an operation in
  which a response body that is not the expected format at all (for example a proxy HTML error page)
  should raise `RestApiDeserializationException<T>` instead of returning `default`. The scope records
  `AnyTransmitted` and `AnyUnparseableResponse`. Scopes flow with the asynchronous execution context and
  nest; disposing restores the previous scope.

```csharp
using RestApiCommunication.Client;

using (var scope = RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true))
{
    // calls made here treat an unparseable body as a failure
    if (scope.AnyUnparseableResponse)
        Console.WriteLine("At least one response was not in the expected format.");
}
```

- `RestApiCallTimingScope.Begin()` — collects send and log-write timings for calls made inside the scope
  (`CallCount`, `SendSummary`, `LogWriteSummary`).

```csharp
using RestApiCommunication.Client;

using (var timing = RestApiCallTimingScope.Begin())
{
    // ... make calls ...
    Console.WriteLine($"{timing.CallCount} calls; send {timing.SendSummary}; log {timing.LogWriteSummary}");
}
```

## Extension points

| Extension point | Where | Use |
| --- | --- | --- |
| `MessageInspector` | wrapper | Logging, metrics, stubbing the transport in tests |
| `ResponseHandlePolicyList` | wrapper and transmit options | Retry, redirect, 401 and custom policies |
| `ExceptionHandlePolicy` | transmit options | Decide what failed responses and exceptions return |
| `Authentication` | wrapper and transmit options | Credentials and tokens |
| `CustomAction*`, `CustomValidator*` | transmit options | Hooks around serialization and deserialization |
| `ReportedStatusResolver` | transmit options | Reclassify the status reported to the inspector |
| `OnBeforeRequest`, `OnAfterResponse` | `RestApiRequest` | Inspect or modify raw HTTP messages |
| `ExecutionContext` | `RestApiClientAbstractWrapper<TContext>` | Ambient scope around each transmit |
| `LogException`, `LogCustomException` | wrapper | Record failures |
| `RestApiJsonSettings.Use` | process | JSON contract |

## Design notes and gotchas

- **Wrappers create a `RestApiClient` per call**, but the expensive part — the `HttpClient` and its
  handler — is pooled, so this is cheap.
- **The wrapper decides what "success" means** (200/201/202). `RestApiClient` does not.
- **Policies run inside the transport**, before the wrapper's status check. A policy that follows a redirect
  or refreshes a token returns the *final* response to the wrapper.
- **Options are cloned by helpers.** See the clone gotcha for `ResponseEncoding` and `SslProtocolType`
  in the [README](../README.md#transmit-options-reference).
- **Static JSON settings.** Configure `RestApiJsonSettings` once per process, ideally in each client
  class's static constructor.

See also: [Serialization](serialization.md) · [Policies and error handling](policies-and-error-handling.md) ·
[Logging and masking](logging-and-masking.md) · [HTML log viewer](html-log-viewer.md)
