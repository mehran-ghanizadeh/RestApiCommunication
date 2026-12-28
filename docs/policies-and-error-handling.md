**Language:** English | [فارسی (Persian)](fa/policies-and-error-handling.md) · [Back to README](../README.md)

# Policies and error handling

This guide covers authentication, the response-handle policies (retry, redirect, unauthorized/token
refresh), the exception-handle policies, the exception types, status reporting, and timeouts.

## Contents

- [Authentication](#authentication)
- [Response-handle policies](#response-handle-policies)
  - [Conditions](#conditions)
  - [Retry](#retry)
  - [Redirect](#redirect)
  - [Unauthorized / token refresh](#unauthorized--token-refresh)
  - [Custom policies](#custom-policies)
- [Error handling](#error-handling)
  - [Status codes](#status-codes)
  - [Exception-handle policies](#exception-handle-policies)
  - [Exceptions](#exceptions)
  - [`ReportedStatusResolver`](#reportedstatusresolver)
- [Timeouts and cancellation](#timeouts-and-cancellation)
- [Decision flow](#decision-flow)
- [Best practices](#best-practices)

## Authentication

All authentication types derive from `RestApiAuthentication` (namespace
`RestApiCommunication.Model.Authentication`). Set one on the client (`Authentication`, used for every
call) or on the transmit options (`Authentication`, used for that call only). The per-call value wins.

| Type | Header produced |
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

The token types derive from `RestApiCustomNameAccessTokenAuthentication`. A fixed token is wrapped in a
delegate that always returns it.

A token delegate has the signature `RestApiAccessToken RestApiAccessTokenDelegate(bool forceOverwrite)`.
It is called with `false` to obtain the current token and with `true` when a 401 policy asks for a fresh one:

```csharp
using RestApiCommunication.Model.Authentication;

Authentication = new RestApiBearerAccessTokenAuthentication(forceOverwrite =>
{
    var token = forceOverwrite ? tokenCache.Refresh() : tokenCache.GetOrRefresh();
    return new RestApiAccessToken { Token = token, Expiration = TimeSpan.FromMinutes(30) };
})
{
    RetryIfUnauthorizedAccessPolicyDefined = true   // opt in to refresh-and-retry on 401
};
```

Asynchronous token delegate:

```csharp
Authentication = new RestApiAsyncBearerAccessTokenAuthentication(async (forceOverwrite, ct) =>
{
    var token = await tokenService.GetTokenAsync(forceOverwrite, ct);
    return new RestApiAccessToken { Token = token };
})
{
    RetryIfUnauthorizedAccessPolicyDefined = true
};
```

`RestApiAsyncBearerAccessTokenAuthentication` throws `InvalidOperationException` on synchronous calls.
On a 401 the policy awaits the delegate with `forceOverwrite = true` but does not keep its return value;
the retried request asks the delegate again with `false`. The delegate should therefore cache the token it
refreshed, and return that cached token when called with `false`.

`RestApiAccessToken` has `Token`, `Expiration` (`TimeSpan?`) and `HasValue`. `Expiration` is
informational for your cache; the library does not schedule refreshes from it.

Network credentials are applied to the HTTP handler, and the credential identity is part of the
`HttpClient` pool key, so different credentials never share a handler:

```csharp
Authentication = new RestApiNetworkCredentialAuthentication("svc-user", "svc-password", "CORP");
```

Arbitrary headers can also be added directly:

```csharp
CustomRequestHeaders.Add(new RestApiHeaderXAuthToken(apiKey));
CustomRequestHeaders.Add(new RestApiHeader("X-Api-Key", apiKey));
```

Per-call authentication overrides the client's:

```csharp
using var options = new RestApiTransmitAsyncOptions(GetDataAsync)
{
    Authentication = new RestApiBearerAccessTokenAuthentication(oneOffToken)
};
```

## Response-handle policies

A response-handle policy inspects each response before it is returned and may re-send the request.
Policies implement `IRestApiResponseHandlePolicy` and normally derive from
`RestApiBaseResponseHandlePolicy`. They live in `ResponseHandlePolicyList` of the transmit options and
run in list order.

A newly created transmit options object starts with:

```text
[
    RestApiResponseHandlePolicyUnauthorizedAccess.GetTokenAndRetryDefaultSettings,
    RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings,
    .. wrapper.ResponseHandlePolicyList
]
```

```text
response ──► policy[0] ──► policy[1] ──► ... ──► policy[n] ──► final response
                 │             │
                 └─ may call execute(options) to re-send; the re-send runs ALL policies again
```

Because a re-send runs the whole pipeline again, policies see the response of every attempt.

### Conditions

Whether a policy acts is decided by its `Condition` (`RestApiResponseHandleCondition`):

```text
public sealed class RestApiResponseHandleCondition
{
    public List<HttpStatusCode> StatusCodes { get; set; }   // matches the response status
    public List<string> RegexPatterns { get; set; }        // matches the response body
    public Func<string, bool> CustomValidator { get; set; } // matches the response body
    public bool MeetsCondition(RestApiResponse response);   // true when ANY of the three matches
}
```

The three criteria are combined with OR. An empty list or a `null` validator never matches.

### Retry

`RestApiResponseHandlePolicyRetry` (namespace `RestApiCommunication.Model.ResponseHandlePolicies.Retry`):

| Factory | Condition |
| --- | --- |
| `RetryIfEmptyDefaultSettings` | Empty body; 5 retries, 5 seconds apart |
| `RetryIfEmpty(retryCount, delay, httpStatusCodes = null, customActionToRunBeforeRetry = null)` | Empty body, or one of the status codes |
| `RetryIfCondition(retryCount, delay, customValidator, httpStatusCodes = null, customActionToRunBeforeRetry = null)` | `customValidator(body)` is true, or one of the status codes |

```csharp
using System.Net;
using RestApiCommunication.Model.ResponseHandlePolicies.Retry;

public Task<JobStatus> WaitForJobAsync(string jobId)
{
    using var options = new RestApiTransmitAsyncOptions(GetDataAsync);

    options.ResponseHandlePolicyList.Add(
        RestApiResponseHandlePolicyRetry.RetryIfCondition(
            retryCount: 5,
            delay: TimeSpan.FromSeconds(2),
            customValidator: body => body is not null && body.Contains("\"state\":\"running\""),
            httpStatusCodes: [HttpStatusCode.ServiceUnavailable, HttpStatusCode.TooManyRequests],
            customActionToRunBeforeRetry: force => Console.WriteLine("retrying...")));

    return dummy.SendDummyReceiveAsJsonAsync<JobStatus>($"jobs/{jobId}", options);
}

public sealed class JobStatus
{
    public string State { get; set; }
}
```

Retry on an empty body only:

```csharp
using RestApiCommunication.Model.ResponseHandlePolicies.Retry;

options.ResponseHandlePolicyList.Add(
    RestApiResponseHandlePolicyRetry.RetryIfEmpty(retryCount: 3, delay: TimeSpan.FromSeconds(1)));
```

How it works: when the condition matches and `RetryCount > 0`, the policy runs
`CustomActionToRunBeforeRetry`, waits `DelayBetweenRequests`, decrements `RetryCount` and re-sends.
When the retry budget is exhausted while the condition still matches, the policy throws
`RestApiTransmitFailedUnauthorizedException` (despite its name, this is also what the retry and redirect
policies throw when they run out of attempts) and restores its counter.

Each factory returns a fresh instance, because `RetryCount` is counted down per call. Do not share one
retry policy instance between concurrent calls. A policy stored on the wrapper's
`ResponseHandlePolicyList` is shared by all calls of that client, so prefer adding stateful policies per
call, or make custom policies stateless.

Retries are not conditional on the HTTP method being idempotent; only retry non-idempotent requests when
the condition proves the server did not process them.

### Redirect

`RestApiClientOptions.AllowAutoRedirect` is `false` by default, so `HttpClient` returns the 3xx response
and the redirect policy handles it.

| Policy | Behaviour on `302 Found` / `307 Temporary Redirect` |
| --- | --- |
| `RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings` | Follow `Location` (3 times by default) — **default** |
| `RestApiResponseHandlePolicyRedirect.ApplyRedirection(retryCount)` | Follow `Location` up to `retryCount` times |
| `RestApiResponseHandlePolicyRedirect.IgnoreAndReturnResponse` | Return the 3xx response unchanged |
| `RestApiResponseHandlePolicyRedirect.ThrowException` | Throw `RestApiTransmitFailedRedirectException` (sync); the async path throws `RestApiTransmitFailedUnauthorizedException` |

The apply policy reads the `Location` header, replaces the request URL with the `Location` value without
its query string, carries a `Set-Cookie` value over to the next request, waits one
second (`DelayBetweenRequests`) and re-sends. The request keeps its original method and body. When the
redirect budget is exhausted it throws `RestApiTransmitFailedUnauthorizedException`. If the response has
no `Location` header, the URL is left unchanged.

To surface redirects instead of following them, replace the default policy:

```csharp
using RestApiCommunication.Model.ResponseHandlePolicies.Redirect;

using var options = new RestApiTransmitAsyncOptions(GetDataAsync);
options.ResponseHandlePolicyList.RemoveAll(p => p is RestApiResponseHandlePolicyRedirect);
options.ResponseHandlePolicyList.Add(RestApiResponseHandlePolicyRedirect.IgnoreAndReturnResponse);
```

The default condition covers `302` and `307`. To also react to other redirect codes, change the condition:

```csharp
var redirect = RestApiResponseHandlePolicyRedirect.ApplyRedirection(5);
redirect.Condition.StatusCodes =
[
    HttpStatusCode.MovedPermanently,   // 301
    HttpStatusCode.Redirect,           // 302
    HttpStatusCode.SeeOther,           // 303
    HttpStatusCode.TemporaryRedirect,  // 307
    HttpStatusCode.PermanentRedirect   // 308
];
options.ResponseHandlePolicyList.RemoveAll(p => p is RestApiResponseHandlePolicyRedirect);
options.ResponseHandlePolicyList.Add(redirect);
```

Alternatively, when you build `RestApiClientOptions` yourself, `AllowAutoRedirect = true` lets the handler
follow redirects automatically.

### Unauthorized / token refresh

`RestApiResponseHandlePolicyUnauthorizedAccess` (namespace
`RestApiCommunication.Model.ResponseHandlePolicies.UnauthorizedAccess`) reacts to `401 Unauthorized`:

| Policy | Behaviour |
| --- | --- |
| `GetTokenAndRetryDefaultSettings` | Refresh the token and retry, 5 retries, 5 seconds apart — **default** |
| `GetTokenAndRetry(retryCount, delay)` | Same with custom limits |
| `IgnoreAndReturnResponse` | Return the 401 response unchanged |
| `ThrowException` | Throw `RestApiTransmitFailedUnauthorizedException` |

The get-token-and-retry policy only acts when the request's authentication is a token authentication with
`RetryIfUnauthorizedAccessPolicyDefined = true`:

- `RestApiCustomNameAccessTokenAuthentication` and its subclasses (Basic, Bearer, no-prefix, custom name):
  calls `UpdateTokenDelegate(true)`, waits, and re-sends.
- `RestApiAsyncBearerAccessTokenAuthentication` (asynchronous calls only): awaits `RefreshTokenAsync`.

If the flag is `false`, or the request uses username/password or network credentials, a 401 passes
through unchanged and is then handled by the wrapper's status check and exception-handle policy.

A 401 whose body says the caller's IP address is not allowed (for example `IP Address is not allowed`,
`IP not whitelisted`, `IP address is not permitted`)
is not retried, because a new token cannot fix it; the policy throws
`RestApiTransmitFailedUnauthorizedException` immediately. The same exception is thrown when the retry
budget is exhausted.

```csharp
using RestApiCommunication.Model.ResponseHandlePolicies.UnauthorizedAccess;

using var options = new RestApiTransmitAsyncOptions(PostDataAsync);
options.ResponseHandlePolicyList.RemoveAll(p => p is RestApiResponseHandlePolicyUnauthorizedAccess);
options.ResponseHandlePolicyList.Add(RestApiResponseHandlePolicyUnauthorizedAccess.ThrowException);
```

Custom limits:

```csharp
options.ResponseHandlePolicyList.RemoveAll(p => p is RestApiResponseHandlePolicyUnauthorizedAccess);
options.ResponseHandlePolicyList.Add(
    RestApiResponseHandlePolicyUnauthorizedAccess.GetTokenAndRetry(retryCount: 2, delay: TimeSpan.FromSeconds(1)));
```

### Custom policies

```csharp
using RestApiCommunication.Model;
using RestApiCommunication.Model.ResponseHandlePolicies;
using RestApiCommunication.Model.TransmitOptions;

public sealed class RetryOnRateLimitPolicy(int maxRetries, TimeSpan delay) : RestApiBaseResponseHandlePolicy
{
    private int remaining = maxRetries;

    public override RestApiResponseHandleCondition Condition { get; set; } = new()
    {
        StatusCodes = [System.Net.HttpStatusCode.TooManyRequests]
    };

    public override RestApiResponse HandleCondition(
        RestApiResponse response, RestApiRequest request, RestApiTransmitOptions options,
        Func<RestApiTransmitOptions, RestApiResponse> execute)
    {
        if (remaining > 0 && Condition.MeetsCondition(response))
        {
            remaining--;
            Task.Delay(delay).GetAwaiter().GetResult();
            return execute(options);
        }
        return response;
    }

    public override async Task<RestApiResponse> HandleConditionAsync(
        RestApiResponse response, RestApiRequest request, RestApiTransmitAsyncOptions options,
        Func<RestApiTransmitAsyncOptions, Task<RestApiResponse>> execute)
    {
        if (remaining > 0 && Condition.MeetsCondition(response))
        {
            remaining--;
            await Task.Delay(delay, options?.CancellationToken ?? CancellationToken.None);
            return await execute(options);
        }
        return response;
    }
}

// Register it for every call of a client:
public sealed class CatalogClient : RestApiClientAbstractWrapper
{
    public CatalogClient()
    {
        ResponseHandlePolicyList.Add(new RetryOnRateLimitPolicy(3, TimeSpan.FromSeconds(1)));
    }
}
```

A policy that reacts to a body pattern:

```csharp
public sealed class RetryWhileQueuedPolicy : RestApiBaseResponseHandlePolicy
{
    public override RestApiResponseHandleCondition Condition { get; set; } = new()
    {
        RegexPatterns = ["\"status\"\\s*:\\s*\"queued\""]
    };

    public override async Task<RestApiResponse> HandleConditionAsync(
        RestApiResponse response, RestApiRequest request, RestApiTransmitAsyncOptions options,
        Func<RestApiTransmitAsyncOptions, Task<RestApiResponse>> execute)
    {
        if (!Condition.MeetsCondition(response))
            return response;

        await Task.Delay(TimeSpan.FromSeconds(2), options?.CancellationToken ?? CancellationToken.None);
        return response;   // observe only; return the queued response
    }
}
```

Policies added to the wrapper's `ResponseHandlePolicyList` are appended after the two default policies.
Because a policy instance keeps its own counters, create a new instance per client/call when the policy is stateful.
`RestApiBaseResponseHandlePolicy` also has an `Order` property, but the transport runs policies in list
order and does not sort by `Order`.

## Error handling

### Status codes

The wrapper considers a response failed when its status is anything other than `200 OK`, `201 Created`
or `202 Accepted`. For a failed response it calls `LogCustomException` and then
`ExceptionHandlePolicy.HandleResponse`. `RestApiClient` itself returns the `RestApiResponse` for any status.

Note that `204 No Content` counts as failed for the wrapper, and its empty body also triggers
`RestApiEmptyResponseException` unless `ThrowErrorOnEmptyResponse = false`.

### Exception-handle policies

`RestApiExceptionHandlePolicy` (namespace `RestApiCommunication.Exceptions.ExceptionHandlePolicy`) decides
what the wrapper returns or throws:

| Policy | On exception | On failed response |
| --- | --- | --- |
| `IgnoreAndReturnResponse` (default) | rethrows | returns the response body |
| `new RestApiExceptionHandlePolicyIgnoreAndReturnResponse([status codes])` | rethrows | throws `RestApiTransmitFailedException` for the listed codes, otherwise returns the body |
| `ReturnNull` | returns `null` | returns `null` |
| `ThrowException` | rethrows | throws `RestApiTransmitFailedException`, or `RestApiSoapFaultException` for a SOAP fault |

```csharp
using System.Net;
using RestApiCommunication.Exceptions;
using RestApiCommunication.Exceptions.ExceptionHandlePolicy;

using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
{
    // Return bodies for most failures, but throw on 404 and 409.
    ExceptionHandlePolicy = new RestApiExceptionHandlePolicyIgnoreAndReturnResponse(
        [HttpStatusCode.NotFound, HttpStatusCode.Conflict])
};

var request = new CreateOrderRequest { Sku = "ABC-1", Quantity = 2 };

try
{
    var order = await request.SendObjectAsJsonAsync<CreateOrderRequest, Order>("orders", options);
}
catch (RestApiTransmitFailedException ex)
{
    Console.WriteLine($"{(int)ex.StatusCode} {ex.StatusCode} from {ex.Target}");
    Console.WriteLine(ex.Content);
}
```

With the default policy, the body of a failed response (for example a JSON error document) is returned to
the helper and deserialized into `TOutput`. If the error body has a different shape, the result may be an
object with default values, or `default` if the body is not JSON at all. Use `ThrowException` when
callers must not mistake an error body for a successful result.

Exceptions that derive from `RestApiException` (timeouts, empty responses, transmit failures,
(de)serialization errors) propagate from the wrapper regardless of the exception-handle policy.

### Exceptions

| Exception | Thrown when | Useful members |
| --- | --- | --- |
| `RestApiException` | Base class for library exceptions | |
| `RestApiTransmitFailedException` | A failed response and a policy that throws | `StatusCode`, `Content`, `Target` |
| `RestApiTransmitFailedUnauthorizedException` | 401 policy throws, or retry/redirect budget exhausted | `Content` |
| `RestApiTransmitFailedRedirectException` | Redirect throw policy (sync) | `Content` |
| `RestApiEmptyResponseException` | Empty body with `ThrowErrorOnEmptyResponse = true` | `RawRequest` |
| `RestApiSerializationException<T>` | Request serialization failed | |
| `RestApiDeserializationException<T>` | Response deserialization failed | `Content` |
| `RestApiSoapFaultException` | SOAP fault in the response | `FaultCode`, `SubCode`, `Reason`, `FaultActor`, `AdditionalDetails` |
| `RestApiTimeoutException` | The deadline elapsed | `CallerCancelled` |
| `RestApiSemaphoreOverflowTimeoutException` | Timeout while waiting for capacity | |
| `RestApiCancelledBeforeTransmitException` | Caller's token already cancelled before sending | |

The message of `RestApiTransmitFailedException` includes the status, the target and a masked, single-line
snippet of the body (up to 512 characters); `Content` holds the full body.

Catch from most specific to least specific:

```csharp
using RestApiCommunication.Exceptions;

var client = new OrdersClient("https://api.example.com/v1", "token");

try
{
    var order = await client.GetOrderAsync("42");
}
catch (RestApiCancelledBeforeTransmitException)
{
    // nothing was sent
}
catch (RestApiTimeoutException ex)
{
    Console.WriteLine($"Timed out; caller cancelled: {ex.CallerCancelled}");
}
catch (RestApiTransmitFailedUnauthorizedException ex)
{
    Console.WriteLine("Unauthorized or retry budget exhausted: " + ex.Content);
}
catch (RestApiTransmitFailedException ex)
{
    Console.WriteLine($"{(int)ex.StatusCode}: {ex.Content}");
}
catch (RestApiDeserializationException<Order> ex)
{
    Console.WriteLine("Unreadable response: " + ex.Content);
}
catch (RestApiException ex)
{
    Console.WriteLine(ex.Message);
}
```

### `ReportedStatusResolver`

Some APIs answer `200 OK` and put the failure in the body. `ReportedStatusResolver` lets the call report a
different status to the message inspector (the logging seam) without changing the response itself:

```csharp
using System.Net;

using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
{
    ReportedStatusResolver = (body, statusSent) =>
        statusSent == HttpStatusCode.OK && body is not null && body.Contains("\"status\":\"error\"")
            ? HttpStatusCode.BadRequest
            : statusSent
};
```

The resolver receives `(body, statusTheServerSent)` and returns the status to report. If it throws, the
real status is reported. The file log still shows the status line that came off the wire.

### Timeouts and cancellation

```csharp
using var cts = new CancellationTokenSource();
using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
{
    CancellationContext = CancellationContext.CreateMergedCancellationContext(cts.Token, TimeSpan.FromSeconds(20))
};
```

- `CancellationContext.FromTimeout(timeout)` — deadline only.
- `new CancellationContext(token, timeout)` — caller token linked with an optional deadline.
- `CancellationContext.CreateMergedCancellationContext(callerToken, timeout)` — picks the right combination.
- Synchronous wrapper methods set the context from their `TimeSpan timeout` argument.
- With no timeout at all, the transport uses 180 seconds.

When the deadline elapses, `RestApiTimeoutException` is thrown. If the caller's token is already cancelled
when an asynchronous call reaches the transport, `RestApiCancelledBeforeTransmitException` is thrown and
no request is sent. If the caller cancels while the request is in flight, the timeout exception has
`CallerCancelled = true`.

For logging, a call that failed before any response reports `408` to the message inspector for timeouts
and `502` for connection failures (refused, DNS, TLS).

## Decision flow

```text
response received
   │
   ▼
response-handle policies (in list order)
   ├─ 401 + token auth opted in ─► refresh token, wait, re-send (or throw when exhausted / IP refused)
   ├─ 302/307 ─► follow Location, wait 1 s, re-send (or return / throw, depending on policy)
   └─ retry condition matches ─► wait, re-send (or throw when exhausted)
   │
   ▼
empty body? ── yes & ThrowErrorOnEmptyResponse ──► RestApiEmptyResponseException
   │
   ▼
wrapper: status in {200, 201, 202}?
   ├─ yes ─► return body ─► deserialize
   └─ no  ─► LogCustomException ─► ExceptionHandlePolicy.HandleResponse
                 ├─ IgnoreAndReturnResponse ─► return body (or throw for listed codes)
                 ├─ ReturnNull ─► null
                 └─ ThrowException ─► RestApiTransmitFailedException / RestApiSoapFaultException
```

## Best practices

- Opt in to 401 refresh explicitly with `RetryIfUnauthorizedAccessPolicyDefined = true`, and make the token
  delegate cache refreshed tokens.
- Create retry policies per call; never share a stateful policy between concurrent calls.
- Choose `ThrowException` for commands (create, pay, cancel) and consider the default for queries whose
  error bodies you inspect.
- Always pass a timeout for asynchronous calls; the 180-second fallback is rarely what you want.
- Treat `RestApiCancelledBeforeTransmitException` as "not sent" and other timeouts as "outcome unknown".

See also: [Architecture](architecture.md) · [Serialization](serialization.md) ·
[Logging and masking](logging-and-masking.md)
