# HTML log viewer

[Back to README](../README.md)

The `RestApiCommunication.LogViewer` namespace turns the plain-text captures described in
[logging-and-masking.md](logging-and-masking.md) into a self-contained HTML page: colorized sections,
collapsible transactions, JSON/XML bodies shown as expandable trees, a synthesized cURL command per
request, and theme, font and wrap controls.

## ASP.NET Core integration

```csharp
using RestApiCommunication.LogViewer;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.UseLogHtml(options =>
{
    options.PathPrefixes = ["/logs"];          // only inspect these paths (default: every path)
    options.MaxContentBytes = 4 * 1024 * 1024; // default: 8 MB
    options.BypassQueryKey = "raw";            // default
});

app.MapGet("/logs/{name}", (string name) =>
    Results.Text(File.ReadAllText(Path.Combine("logs", name)), "text/plain"));

app.Run();
```

`UseLogHtml()` without arguments uses the default `LogHtmlOptions`.

Place the middleware downstream of authentication and authorization, and upstream of the endpoints that
serve the logs.

### How the middleware decides

`LogHtmlMiddleware` buffers the response of GET/HEAD requests and rewrites it only when all of these hold:

- the response status is `200`;
- the content type starts with `text/plain`;
- the response is not an attachment (`Content-Disposition`) and not encoded (`Content-Encoding`);
- the body is not empty and not larger than `MaxContentBytes`;
- `LogHtmlRenderer.IsLogCapture` recognizes the body as a capture;
- the request does not carry the bypass query key (`?raw` or `?raw=1`; `?raw=0` and `?raw=false` do not bypass).

In every other case — including a renderer exception — the original bytes are returned unchanged.

### `LogHtmlOptions`

| Property | Default | Description |
| --- | --- | --- |
| `MaxContentBytes` | `8 * 1024 * 1024` | Larger responses pass through untouched |
| `PathPrefixes` | `null` (every path) | Restrict the middleware to these path prefixes |
| `BypassQueryKey` | `"raw"` | Query key that returns the original text |

## Rendering directly

```csharp
using RestApiCommunication.LogViewer;

string logText = await File.ReadAllTextAsync("logs/orders.log");

if (LogHtmlRenderer.IsLogCapture(logText))
{
    string html = LogHtmlRenderer.Render(logText, title: "Orders log");
    await File.WriteAllTextAsync("logs/orders.html", html);
}
```

- `IsLogCapture(string text)` checks a fixed prefix of the text for the request/response banners or the file header.
- `Render(string logText, string title = null)` returns the complete HTML document, including CSS and
  JavaScript; it never returns `null`. When `title` is omitted, the title is derived from the capture's file header.

## Browser preferences

The page stores the chosen theme, font and wrap mode in `localStorage` under
`restapi-log-theme`, `restapi-log-font` and `restapi-log-wrap`.
