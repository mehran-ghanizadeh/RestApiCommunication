**Language:** English | [فارسی (Persian)](fa/logging-and-masking.md) · [Back to README](../README.md)

# Logging, cURL synthesis and masking

This guide explains how RestApiCommunication captures requests and responses, how you plug in your own
logger, what the capture format looks like, how sensitive values are masked, and how cURL commands are
synthesized from captures.

## Contents

- [The logging seam: `IHttpMessageInspector`](#the-logging-seam-ihttpmessageinspector)
- [Writing captures to files](#writing-captures-to-files)
- [Capture format](#capture-format)
- [Transmit facts](#transmit-facts)
- [Sensitive-data masking](#sensitive-data-masking)
- [cURL synthesis](#curl-synthesis)
- [`CacheLog`](#cachelog)
- [Status reported to the inspector](#status-reported-to-the-inspector)
- [Execution context: `IExecutionContextAccessor`](#execution-context-iexecutioncontextaccessor)
- [Best practices](#best-practices)

## The logging seam: `IHttpMessageInspector`

`RestApiClient` does not write files itself. It hands formatted request and response captures to the
`IHttpMessageInspector` passed to its constructor:

```text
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
  tests and custom transports. The synchronous path uses `CustomTransmitDelegate`; the asynchronous path
  uses `CustomTransmitDelegateAsync`.
- The transport calls the overload that takes only the capture text (and the correlation state).

A wrapper plugs in its inspector by overriding `MessageInspector`:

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

## Writing captures to files

The captures contain the placeholders `%%Action%%` and `%%DateTime%%`. The inspector is expected to
replace them with the action name and the time it writes the entry. A file-based inspector can pair the
request and response through the correlation state:

```csharp
using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using RestApiCommunication.MessageInspector;

public sealed class FileInspector(string directory, string action) : RestApiMessageInspector
{
    private string Fill(string text) => text
        .Replace("%%Action%%", action)
        .Replace("%%DateTime%%", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));

    public override object BeforeSendRequest(string request)
    {
        var path = Path.Combine(directory, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.log");
        File.AppendAllText(path, Fill(request));
        return path;   // correlation state: the file this transaction belongs to
    }

    public override void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode, object correlationState)
    {
        if (correlationState is string path)
            File.AppendAllText(path, Fill(reply));
    }

    public override Task<object> BeforeSendRequestAsync(string request, CancellationToken cancellationToken = default)
        => Task.FromResult(BeforeSendRequest(request));

    public override Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, object correlationState, CancellationToken cancellationToken = default)
    {
        AfterReceiveReply(reply, httpStatusCode, correlationState);
        return Task.CompletedTask;
    }
}
```

Each retry, redirect or token refresh is a new send, so it produces its own request and response captures.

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
  `<response body omitted on success (LogResponseBodyOnlyOnFailure)>`. It can be set on the wrapper or per call.
- `CompletionOption = ResponseHeadersRead` leaves the body unread and logs
  `<response body not read (CompletionOption = ResponseHeadersRead)>`.
- When the request goes through a relay proxy, the logged URL is the original target prefixed with `~ `.
- When a call throws, the inspector receives a capture that starts with `Exception ::` followed by the
  exception and its inner exception.
- If `UnescapeCharactersInLog` is `true` (default), escape sequences in the logged response body are unescaped.

## Transmit facts

The `Transmit:` line records facts that the cURL repro needs but that are not visible in the URL, headers
or body. `CurlTransmitFacts` (namespace `RestApiCommunication.Utilities`) parses and formats it:

| Key | Meaning | cURL effect |
| --- | --- | --- |
| `timeout=<seconds>` | Request timeout | `--max-time <seconds>` |
| `tls=1.2` / `tls=1.3` | Explicit TLS version | `--tlsv1.2` / `--tlsv1.3` |
| `insecure=1` | Certificate validation bypassed | `-k` |
| `proxy=1` | Proxy authorization present | `--proxy "***"` |
| `ser=GraphQL` | GraphQL request | body whitespace compacted |

Example: `timeout=30; tls=1.2; insecure=1`.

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
using RestApiCommunication.Extensions;
using RestApiCommunication.Model;

// Emergency switch: turn body masking off for the whole process.
RestApiLogMaskingOptions.MaskBodies = false;

// Mask a payload yourself before writing it somewhere else:
string safe = RestApiLogMasking.MaskIfEnabled(payload);

// Mask only if the caller did not opt out:
string safeUnlessSkipped = RestApiLogMasking.MaskIfEnabled(payload, skip: false);
```

- The URL is masked as well, so credentials passed in the query string do not reach the log.
- Header masking is independent of the body switches.
- The response is masked too: the request may carry a password, but it is the response that hands back a
  reusable session token.
- If the masker fails on a payload, the body is replaced by
  `<body omitted: sensitive-value masking failed>` (`RestApiLogMasking.MaskFailedPlaceholder`) rather than
  written unmasked, and the call itself is not failed.
- The message snippet inside `RestApiTransmitFailedException` is masked too.
- Masking happens when the capture is written. Anything that renders the capture later (including the cURL
  synthesis) shows what the file holds.

## cURL synthesis

The cURL command is **not** stored in the log file. The HTML log viewer (`LogHtmlRenderer`) rebuilds it
when rendering, from the request's method, URL, headers and body in the capture plus the `Transmit:`
facts line (`CurlTransmitFacts`). This keeps captures small. `Curl.Build` is public:

```csharp
using RestApiCommunication.Utilities;

string command = Curl.Build(
    method: "POST",
    url: "https://api.example.com/v1/orders",
    headers: [("Content-Type", "application/json"), ("Authorization", "***")],
    body: "{\"sku\":\"ABC-1\"}",
    facts: default);

// With transmit facts parsed from the log:
if (CurlTransmitFacts.TryParse("timeout=30; tls=1.2", out var facts))
{
    string withFacts = Curl.Build("GET", "https://api.example.com/v1/orders/42", [], null, facts);
}
```

- `User-Agent` becomes `-A`; other headers become `-H`.
- The body is passed with `-d`, or with `-F` for `multipart/form-data`.
- Values are escaped for the shell, so a copied command cannot inject extra shell commands.
- If building fails, the result is `<Unable to generate cURL: ...>`.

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
A cache capture has no `Url:` or `Headers:` section; instead the request part has a `Cache:` section
naming the cache. The key is written as the request body, and the payload as the response body.

## Status reported to the inspector

`AfterReceiveReply` receives the HTTP status alongside the capture:

- For a response, it is the status the server sent, unless `ReportedStatusResolver` maps it to another
  status based on the body.
- For a failure before any response, timeouts report `408 Request Timeout` and connection failures
  (refused, DNS, TLS, truncated response) report `502 Bad Gateway`. Other failures report `null`.

## Execution context: `IExecutionContextAccessor`

`IExecutionContextAccessor` and `IExecutionContext` (namespace `RestApiCommunication.Interfaces`) let a
client run every transmit inside an ambient scope, such as a correlation scope or a unit of work.
`RestApiClientAbstractWrapper<TContext>` implements the accessor and exposes `ExecutionContext`.
See [architecture.md](architecture.md#execution-context-restapiclientabstractwrappertcontext).

## Best practices

- Keep body masking on in production; use `SkipBodyMasking` only for services whose payloads are known to
  contain no secrets and only in controlled environments.
- Replace `%%Action%%` and `%%DateTime%%` in the inspector; otherwise the placeholders appear in the viewer.
- Make inspectors fast and exception-safe; they run inline with every call.
- Store captures where the HTML log viewer can serve them as `text/plain`.

See also: [HTML log viewer](html-log-viewer.md) · [Architecture](architecture.md) ·
[Policies and error handling](policies-and-error-handling.md)
