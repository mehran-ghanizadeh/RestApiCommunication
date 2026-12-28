# Architecture

[Back to README](../README.md)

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

## High-level API: `RestApiClientAbstractWrapper`

`RestApiClientAbstractWrapper` is the base class application clients derive from. It owns the
per-service settings and the protected send methods:

| Member | Description |
| --- | --- |
| `__SetEndPoint(string)` | Sets the base URL used by `AbsoluteUrl` |
| `AbsoluteUrl(string urlChunk, params string[] args)` | Returns absolute URLs unchanged; joins relative ones to the base URL; formats with `args` only when arguments are passed |
| `CustomRequestHeaders` | Headers added to every request of this client |
| `Authentication` | Authentication used when the transmit options do not set their own |
| `Encoding` | Request body encoding (default UTF-8) |
| `ResponseHandlePolicyList` | Policies appended to every transmit options object created for this client |
| `MessageInspector` | Logging/inspection seam (`RestApiDummyMessageInspector` by default) |
| `ProxyUrl` | Relay proxy address (see [Relay proxy headers](../README.md#relay-proxy-headers)) |
| `CustomUniqueKey` | Part of the pooled `HttpClient` key |
| `IgnoreSslCertificateValidation` | Per-client TLS validation bypass (default `false`) |
| `SkipBodyMasking`, `LogResponseBodyOnlyOnFailure` | Logging switches |
| `LogException`, `LogCustomException` | Virtual hooks; override to record failures |

Protected send methods: `GetData/GetDataAsync`, `PostData/PostDataAsync`, `PutData/PutDataAsync`,
`PatchData/PatchDataAsync`, `DeleteData/DeleteDataAsync`, `DeleteDataWithBodyAsync` (DELETE with a body),
and the multipart variants `PostMultipart`, `PutMultipart`, `PatchMultipart` (sync and async) that take
an `HttpContent`.

`RestApiClientAbstractWrapper<TContext>` adds an `ExecutionContext` (`RestApiInterceptionContext<TContext>`)
and implements `IExecutionContextAccessor`. When the transmit delegate belongs to such a wrapper, the
transmit runs inside that context:

```csharp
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

## Low-level API: `RestApiClient`

```csharp
public class RestApiClient : IDisposable
{
    public RestApiClient(RestApiClientOptions options, IHttpMessageInspector messageInspector);
    public RestApiClientOptions Options { get; }
    public RestApiResponse Execute(RestApiRequest request, RestApiTransmitOptions? transmitOptions, RestApiMethod method);
    public Task<RestApiResponse> ExecuteAsync(RestApiRequest request, RestApiTransmitAsyncOptions? transmitOptions, RestApiMethod method);
}
```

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

`HttpClient` instances are pooled by `RestApiHttpClientFactory.CreateClient`. The pool key includes
every option that shapes the handler (decompression, TLS, certificate validation, redirect and network
credential identity), so clients with different transport settings never share a handler.

## Request and response models

`RestApiRequest` (derives from `RestApiMessage`):

| Property | Description |
| --- | --- |
| `Url` | Absolute URL (or relative when a proxy is configured) |
| `Method` | `RestApiMethod` (default `Get`); the execute methods override it with the method argument |
| `ContentType` | `RestApiContentType` of the body |
| `AcceptContentType` | `Accept` header (default `Any`, `*/*`) |
| `Content` | Body text; for GET, DELETE and HEAD it is appended as the query string |
| `CustomHttpContent` | Arbitrary `HttpContent`, sent as-is |
| `Headers` | `RestApiHeaderCollection` |
| `Cookies` | `List<RestApiCookie>` |
| `Authentication` | `RestApiAuthentication` |
| `Encoding` | Body encoding |
| `OnBeforeRequest`, `OnAfterResponse` | Callbacks on the raw `HttpRequestMessage` / `HttpResponseMessage` |

`RestApiResponse` (derives from `RestApiMessage`): `StatusCode`, `IsSuccessStatusCode`, `Content`,
`ContentLength`, `Encoding`, `Headers` (response and content headers) and `RequestTarget`
(method, scheme, host and path of the request, without the query string).

Header helpers: `AddHeader`, `AddOrUpdateHeader`, `AddHeaders`, `AddOrUpdateHeaders`. Typed header
classes: `RestApiHeaderContentType`, `RestApiHeaderUserAgent`, `RestApiHeaderSoapAction`,
`RestApiHeaderXAuthToken`, `RestApiHeaderAcceptEncoding` (`Default` = `gzip, deflate`).

## Observation scopes

- `RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true)` — marks an operation in
  which a response body that is not the expected format at all (for example a proxy HTML error page)
  should raise `RestApiDeserializationException<T>` instead of returning `default`. The scope records
  `AnyTransmitted` and `AnyUnparseableResponse`.
- `RestApiCallTimingScope.Begin()` — collects send and log-write timings for calls made inside the scope
  (`CallCount`, `SendSummary`, `LogWriteSummary`).
