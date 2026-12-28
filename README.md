# RestApiCommunication

A .NET HTTP client library for REST, JSON, XML, SOAP, GraphQL, form-urlencoded and query-string APIs.
It wraps `HttpClient` with typed send helpers, pluggable serialization, authentication helpers,
response-handle policies (retry, redirect, unauthorized/token refresh), request/response logging with
sensitive-value masking, and an HTML log viewer.

## Requirements

- .NET 10
- [Newtonsoft.Json](https://www.newtonsoft.com/json) 13.0.4
- ASP.NET Core shared framework (for the log-viewer middleware)

## Features

- **Typed transmit helpers** — `SendObjectAsJson`, `SendObjectAsXml`, `SendObjectAsSoapMessage`,
  `SendObjectAsGraphQL`, `SendObjectAsFormUrlEncodedReceiveAsJson`, query-string variants and more,
  in synchronous and asynchronous forms.
- **Serialization** — JSON through Newtonsoft.Json (settings supplied by the host through
  `RestApiJsonSettings.Use`), XML/SOAP envelope writing, GraphQL request bodies and query strings.
- **Authentication** — Basic, Bearer, custom-header tokens, username/password and network credentials,
  including asynchronous token delegates.
- **Response-handle policies** — retry on a condition, follow or surface redirects, and refresh a token
  and retry on unauthorized responses.
- **Timeouts and cancellation** — per-call timeouts, caller cancellation and a watchdog that tells a
  real timeout apart from a caller that gave up.
- **Logging and masking** — request/response dumps and synthesized cURL reproductions, with passwords,
  tokens, API keys, cookies and card data masked in headers, URLs and bodies.
- **Log viewer** — `UseLogHtml` middleware that renders captured log files as HTML with
  collapsible JSON/XML trees, themes and fonts.
- **Relay proxy support** — route a request through a proxy that reads the real target URL from a
  request header (see below).

## Getting started

Add a project reference to `src/RestApiCommunication/RestApiCommunication.csproj`, then derive a client
from `RestApiClientAbstractWrapper`:

```csharp
using Newtonsoft.Json;
using RestApiCommunication.Client;
using RestApiCommunication.Extensions;
using RestApiCommunication.Model.TransmitOptions;
using RestApiCommunication.Serializing;

public sealed class OrdersClient : RestApiClientAbstractWrapper
{
    static OrdersClient()
    {
        // Supply the JSON contract once, before the first request.
        RestApiJsonSettings.Use(new JsonSerializerSettings());
    }

    public Task<string> GetOrderAsync(string id)
    {
        using var options = new RestApiTransmitAsyncOptions((_, _, _) => Task.FromResult(string.Empty));
        return GetDataAsync(null, $"https://api.example.com/orders/{id}", options);
    }
}
```

## Relay proxy header prefix

When `ProxyUrl` is set on the client, the request is sent to the proxy and the original target URL is
carried in a request header. By default that header is named `x-proxy`; long targets are split across
`x-proxy-segments-0`, `x-proxy-segments-1`, and so on. These headers are always omitted from the
logged request headers.

If your proxy expects a different prefix, set it once during startup, before the first proxied request:

```csharp
using RestApiCommunication.Constants;

RestApiProxyHeaderOptions.Prefix = "x-relay";
```

## Log viewer

```csharp
app.UseLogHtml(options =>
{
    options.PathPrefixes = ["/logs"];
});
```

The viewer remembers the chosen theme, font and wrap mode in the browser's `localStorage` under the
keys `restapi-log-theme`, `restapi-log-font` and `restapi-log-wrap`.

## Building and testing

```bash
dotnet build RestApiCommunication.slnx
dotnet test RestApiCommunication.slnx
```

## License

No license has been chosen yet.
