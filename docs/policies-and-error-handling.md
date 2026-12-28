# Policies and error handling

[Back to README](../README.md)

## Authentication

All authentication types derive from `RestApiAuthentication` (namespace
`RestApiCommunication.Model.Authentication`). Set one on the client (`Authentication`, used for every
call) or on the transmit options (`Authentication`, used for that call only).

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

Arbitrary headers can also be added directly:

```csharp
CustomRequestHeaders.Add(new RestApiHeaderXAuthToken(apiKey));
CustomRequestHeaders.Add(new RestApiHeader("X-Api-Key", apiKey));
```

## Response-handle policies

A response-handle policy inspects each response before it is returned and may re-send the request.
Policies implement `IRestApiResponseHandlePolicy` and normally derive from
`RestApiBaseResponseHandlePolicy`. They live in `ResponseHandlePolicyList` of the transmit options and
run in list order.

A newly created transmit options object starts with:

```csharp
[
    RestApiResponseHandlePolicyUnauthorizedAccess.GetTokenAndRetryDefaultSettings,
    RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings,
    .. wrapper.ResponseHandlePolicyList
]
```

Whether a policy acts is decided by its `Condition` (`RestApiResponseHandleCondition`):

```csharp
public sealed class RestApiResponseHandleCondition
{
    public List<HttpStatusCode> StatusCodes { get; set; }   // matches the response status
    public List<string> RegexPatterns { get; set; }        // matches the response body
    public Func<string, bool> CustomValidator { get; set; } // matches the response body
    public bool MeetsCondition(RestApiResponse response);   // true when ANY of the three matches
}
```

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
```

When the retry budget is exhausted while the condition still matches, the policy throws
`RestApiTransmitFailedUnauthorizedException` (despite its name, this is also what the retry and redirect
policies throw when they run out of attempts) and restores its counter.

Each factory returns a fresh instance, because `RetryCount` is counted down per call. Do not share one
retry policy instance between concurrent calls.

### Redirect

`RestApiClientOptions.AllowAutoRedirect` is `false` by default, so `HttpClient` returns the 3xx response
and the redirect policy handles it.

| Policy | Behaviour on `302 Found` / `307 Temporary Redirect` |
| --- | --- |
| `RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings` | Follow `Location` (3 times by default) — **default** |
| `RestApiResponseHandlePolicyRedirect.ApplyRedirection(retryCount)` | Follow `Location` up to `retryCount` times |
| `RestApiResponseHandlePolicyRedirect.IgnoreAndReturnResponse` | Return the 3xx response unchanged |
| `RestApiResponseHandlePolicyRedirect.ThrowException` | Throw `RestApiTransmitFailedRedirectException` (sync) |

The apply policy reads the `Location` header, points the request at it, copies the query string into the
request content for GET/DELETE/HEAD, carries a `Set-Cookie` value over to the next request, waits one
second and re-sends. When the redirect budget is exhausted it throws
`RestApiTransmitFailedUnauthorizedException`.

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

A 401 whose body says the caller's IP address is not allowed (for example `IP Address is not allowed`)
is not retried, because a new token cannot fix it; the policy throws
`RestApiTransmitFailedUnauthorizedException` immediately. The same exception is thrown when the retry
budget is exhausted.

```csharp
using RestApiCommunication.Model.ResponseHandlePolicies.UnauthorizedAccess;

using var options = new RestApiTransmitAsyncOptions(PostDataAsync);
options.ResponseHandlePolicyList.RemoveAll(p => p is RestApiResponseHandlePolicyUnauthorizedAccess);
options.ResponseHandlePolicyList.Add(RestApiResponseHandlePolicyUnauthorizedAccess.ThrowException);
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

Policies added to the wrapper's `ResponseHandlePolicyList` are appended after the two default policies.
Because a policy instance keeps its own counters, create a new instance per client/call when the policy is stateful.

## Error handling

### Status codes

The wrapper considers a response failed when its status is anything other than `200 OK`, `201 Created`
or `202 Accepted`. For a failed response it calls `LogCustomException` and then
`ExceptionHandlePolicy.HandleResponse`. `RestApiClient` itself returns the `RestApiResponse` for any status.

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
using RestApiCommunication.Model.CancellationContext;

using var cts = new CancellationTokenSource();
using var options = new RestApiTransmitAsyncOptions(PostDataAsync)
{
    CancellationContext = CancellationContext.CreateMergedCancellationContext(cts.Token, TimeSpan.FromSeconds(20))
};
```

- `CancellationContext.FromTimeout(timeout)` — deadline only.
- `new CancellationContext(token, timeout)` — caller token linked with an optional deadline.
- `CancellationContext.CreateMergedCancellationContext(callerToken, timeout)` — picks the right combination.

When the deadline elapses, `RestApiTimeoutException` is thrown. If the caller's token is already cancelled
when an asynchronous call reaches the transport, `RestApiCancelledBeforeTransmitException` is thrown and
no request is sent. If the caller cancels while the request is in flight, the timeout exception has
`CallerCancelled = true`.

For logging, a call that failed before any response reports `408` to the message inspector for timeouts
and `502` for connection failures (refused, DNS, TLS).
