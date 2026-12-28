# Logging, cURL synthesis and masking

[Back to README](../README.md)

## The logging seam: `IHttpMessageInspector`

`RestApiClient` does not write files itself. It hands formatted request and response captures to the
`IHttpMessageInspector` passed to its constructor:

```csharp
public interface IHttpMessageInspector
{
    object BeforeSendRequest(string request);
    object BeforeSendRequest(string url, string request, string hostIp = null);
    Task<object> BeforeSendRequestAsync(string url, string request, string hostIp = null, CancellationToken cancellationToken = default);
    Task<object> BeforeSendRequestAsync(string request, CancellationToken cancellationToken = default);

    void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode);
    void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode, object correlationState);
    Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, CancellationToken cancellationToken = default);
    Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, object correlationState, CancellationToken cancellationToken = default);

    RestApiLowLevelTransmitDelegate CustomTransmitDelegate { get; set; }
    RestApiLowLevelTransmitDelegateAsync CustomTransmitDelegateAsync { get; set; }
}
```

- `BeforeSendRequest(request)` receives the request capture. The object it returns is passed back as
  `correlationState` to `AfterReceiveReply(reply, status, correlationState)`, so a logger can pair the two.
- `RestApiMessageInspector` is an abstract base with empty implementations; `RestApiDummyMessageInspector`
  discards everything (the wrapper's default).
- `CustomTransmitDelegate` / `CustomTransmitDelegateAsync` replace the network call. They are meant for
  tests and custom transports.

A wrapper plugs in its inspector by overriding `MessageInspector`:

```csharp
using System.Collections.Concurrent;
using RestApiCommunication.Interfaces;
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

## Capture format

A request capture looks like this (placeholders `%%Action%%` and `%%DateTime%%` are meant to be replaced
by the inspector with the action name and the write time):

```text
============================================================================================ Action: [%%Action%%] ======================

##################### Request #####################

Request Time:
================
%%DateTime%%

Url:
================
[POST]  https://api.example.com/v1/orders

MachineName:
================
WEB01

Headers:
================
Accept        application/json
Authorization ***

Body:
================
⸨
{"sku":"ABC-1","quantity":2,"password":"***"}
⸩

Transmit:
================
timeout=30
```

The response capture:

```text
##################### Response #####################

Reply Time:
================
%%DateTime%%

Headers:
================
HTTP/1.1 201 Created
Content-Type  application/json

Body:
================
⟦
{"id":"42","status":"created"}
⟧

🔚
```

- Request bodies are delimited by `⸨` / `⸩`, response bodies by `⟦` / `⟧`, and a transaction ends with `🔚`.
- The `Transmit:` section is written only when a transmit fact differs from its default (timeout of at
  least one second, explicit TLS version, certificate validation bypass, proxy authorization, GraphQL).
- `LogResponseBodyOnlyOnFailure = true` replaces the body of successful responses with
  `<response body omitted on success (LogResponseBodyOnlyOnFailure)>`.
- `CompletionOption = ResponseHeadersRead` leaves the body unread and logs
  `<response body not read (CompletionOption = ResponseHeadersRead)>`.
- When the request goes through a relay proxy, the logged URL is the original target prefixed with `~ `.

## Sensitive-data masking

Masking replaces sensitive values with `***` (`SensitiveBodyMasker.MaskToken`).

| Component | What it masks |
| --- | --- |
| `SensitiveHttpKeyMasker` | Header, cookie, form and query-string **names** (case-insensitive substring match): `password`, `passwd`, `pwd`, `pass`, `token`, `secret`, `apikey`, `api-key`, `api_key`, `subscription-key` (and spellings), `creditcard`, `cardnumber`, `cvv`, `authorization`, `cookie` |
| `SensitiveBodyMasker` | Sensitive **values** inside JSON, XML/SOAP, form-urlencoded and query-string bodies, matching normalized full field names such as `password`, `token`, `secret`, `authorization`, `cvv`, `session`, `cookie`, `passport`, `apiKey`, `cardNumber`, `creditCard` |
| `RestApiLogMasking.MaskIfEnabled(body, skip)` | Entry point used by the log writers; applies the switches below |

Switches:

| Switch | Default | Effect |
| --- | --- | --- |
| `RestApiLogMaskingOptions.MaskBodies` | `true` | Process-wide switch for body masking |
| `RestApiClientOptions.SkipBodyMasking` (wrapper: `SkipBodyMasking`) | `false` | Per-client opt-out from body masking |

```csharp
using RestApiCommunication.Model;

// Emergency switch: turn body masking off for the whole process.
RestApiLogMaskingOptions.MaskBodies = false;

// Mask a payload yourself before writing it somewhere else:
string safe = RestApiLogMasking.MaskIfEnabled(payload);
```

- The URL is masked as well, so credentials passed in the query string do not reach the log.
- Header masking is independent of the body switches.
- If the masker fails on a payload, the body is replaced by
  `<body omitted: sensitive-value masking failed>` (`RestApiLogMasking.MaskFailedPlaceholder`) rather than
  written unmasked, and the call itself is not failed.
- The message snippet inside `RestApiTransmitFailedException` is masked too.

## cURL synthesis

The cURL command is **not** stored in the log file. The HTML log viewer (`LogHtmlRenderer`) rebuilds it
when rendering, from the request's method, URL, headers and body in the capture plus the `Transmit:`
facts line (`CurlTransmitFacts`). `Curl.Build` is public:

```csharp
using RestApiCommunication.Utilities;

string command = Curl.Build(
    method: "POST",
    url: "https://api.example.com/v1/orders",
    headers: [("Content-Type", "application/json"), ("Authorization", "***")],
    body: "{\"sku\":\"ABC-1\"}",
    facts: default);
```

Because the command is built from the logged text, it contains the same masked values as the capture.

## `CacheLog`

`CacheLog` builds captures for lookups answered from a cache, in the same format, so the HTML viewer
renders them like real calls:

```csharp
using RestApiCommunication.Extensions;

string requestPart = CacheLog.Request(cache: "Redis:0", key: "orders:42");
string replyPart = CacheLog.Reply(payload: "{\"id\":\"42\"}");
```

Pass `requestPart` to `BeforeSendRequest(request)` and `replyPart` to `AfterReceiveReply(reply, status)`.
A cache capture has no `Url:` or `Headers:` section, so no cURL is synthesized and no status is shown.

## Execution context: `IExecutionContextAccessor`

`IExecutionContextAccessor` and `IExecutionContext` (namespace `RestApiCommunication.Interfaces`) let a
client run every transmit inside an ambient scope, such as a correlation scope or a unit of work.
`RestApiClientAbstractWrapper<TContext>` implements the accessor and exposes `ExecutionContext`.
See [architecture.md](architecture.md#high-level-api-restapiclientabstractwrapper).
