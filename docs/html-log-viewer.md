**Language:** English | [فارسی (Persian)](fa/html-log-viewer.md) · [Back to README](../README.md)

# HTML log viewer

The `RestApiCommunication.LogViewer` namespace turns the plain-text captures described in
[logging-and-masking.md](logging-and-masking.md) into a self-contained HTML page: colorized sections,
collapsible transactions, JSON/XML bodies shown as expandable trees, a synthesized cURL command per
request, and theme, font and wrap controls.

## Contents

- [What the viewer shows](#what-the-viewer-shows)
- [ASP.NET Core integration](#aspnet-core-integration)
  - [How the middleware decides](#how-the-middleware-decides)
  - [Pipeline placement](#pipeline-placement)
  - [`LogHtmlOptions`](#loghtmloptions)
- [Getting the raw text](#getting-the-raw-text)
- [Rendering directly](#rendering-directly)
- [Body rendering](#body-rendering)
- [cURL panel](#curl-panel)
- [Toolbar](#toolbar)
- [Browser preferences](#browser-preferences)
- [Troubleshooting](#troubleshooting)
- [Best practices](#best-practices)

## What the viewer shows

- The capture's file header and the action of each transaction.
- Each transaction as a collapsible block (`<details>`/`<summary>`, native HTML), with request and
  response sections, timestamps and the duration when both timestamps can be parsed.
- URL, machine name, headers and bodies, colorized by section.
- JSON and XML bodies as indented, per-node collapsible trees.
- A cURL command synthesized from each request, ready to copy.
- Legacy reply blocks (`#### Replay Time:` / `#### Replay:`) are recognized as responses too.

Unrecognized lines are emitted escaped and verbatim, so a capture with extra sections still renders.

## ASP.NET Core integration

```csharp
using RestApiCommunication.LogViewer;

var builder = WebApplication.CreateBuilder();
var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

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

Detection is by **content**, not by route: any `text/plain` `200` response whose body looks like a
capture is rewritten. Existing endpoints that serve log files therefore get the viewer without any change
to the endpoints themselves.

### How the middleware decides

```text
incoming request
   │ GET or HEAD? ── no ─────────────────────────────► pass through
   │ bypass query key present (and not 0/false)? ─ yes ► pass through
   │ path matches PathPrefixes (if configured)? ─ no ─► pass through
   ▼
buffer the downstream response
   │ status 200?  content type text/plain?  no Content-Disposition?  no Content-Encoding?
   │ 0 < length <= MaxContentBytes?  LogHtmlRenderer.IsLogCapture(body)?  renderer succeeded?
   ├─ all yes ─► write HTML (text/html; charset=utf-8)
   └─ otherwise ► write the original bytes unchanged
```

`LogHtmlMiddleware` buffers the response of GET/HEAD requests and rewrites it only when all of these hold:

- the response status is `200`;
- the content type starts with `text/plain`;
- the response is not an attachment (`Content-Disposition`) and not encoded (`Content-Encoding`);
- the body is not empty and not larger than `MaxContentBytes`;
- `LogHtmlRenderer.IsLogCapture` recognizes the body as a capture;
- the request does not carry the bypass query key (`?raw` or `?raw=1`; `?raw=0` and `?raw=false` do not bypass).

In every other case — including a renderer exception — the original bytes are returned unchanged.
The middleware fails open: a log view that breaks is worse than a log view that is plain.

If the downstream pipeline throws, the buffer is discarded and the exception propagates, so an upstream
exception handler can still write a clean error page.

A leading UTF-8 BOM is ignored when sniffing the body.

### Pipeline placement

Place the middleware downstream of authentication and authorization, and upstream of the endpoints that
serve the logs. That way unauthorized users never receive rendered logs, and the middleware sees the
endpoint's response before it is written to the client.

If response compression is enabled above the middleware, the rendered HTML is compressed on the way out;
the middleware clears `Content-Length` so the length is never wrong.

### `LogHtmlOptions`

| Property | Default | Description |
| --- | --- | --- |
| `MaxContentBytes` | `8 * 1024 * 1024` | Larger responses pass through untouched. The rendered document is several times the size of its source, so the ceiling protects the browser |
| `PathPrefixes` | `null` (every path) | Restrict the middleware to these path prefixes (segment-aware, case-insensitive). Set it on a host that serves a lot of unrelated `text/plain` |
| `BypassQueryKey` | `"raw"` | Query key that returns the original bytes. An empty value disables bypassing |

## Getting the raw text

Append the bypass key to any viewer URL:

```text
/logs/orders.log          → HTML viewer
/logs/orders.log?raw      → original plain text
/logs/orders.log?raw=1    → original plain text
/logs/orders.log?raw=0    → HTML viewer
```

Download endpoints that set `Content-Disposition` are never rewritten, so file downloads keep
delivering the `.txt` file.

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

A minimal endpoint that renders on demand without the middleware:

```csharp
var builder = WebApplication.CreateBuilder();
var app = builder.Build();

app.MapGet("/viewer/{name}", (string name) =>
{
    var text = File.ReadAllText(Path.Combine("logs", name));
    return LogHtmlRenderer.IsLogCapture(text)
        ? Results.Content(LogHtmlRenderer.Render(text, name), "text/html; charset=utf-8")
        : Results.Text(text, "text/plain");
});
```

Because the document is self-contained, a saved `.html` file opens from disk (`file://`) with its
styles, scripts and raw-text actions working.

## Body rendering

- JSON and XML bodies are rendered as trees: indented with literal spaces, each container in a
  `<details>` element so it can be folded. Nodes at depth 4 and deeper start collapsed.
- The tree renderer is strict: if the body is not cleanly structured (truncated capture, unbalanced
  braces, mismatched tags), it falls back to the flat colorizer, which colors what it can and never rejects input.
- Bodies larger than 4,000,000 characters are not turned into trees, and bodies beyond the colorizer's
  limit are shown as plain text.
- The `====` decoration lines become hairlines, and the body delimiter characters become panel borders.
  `?raw` remains the byte-faithful source of truth.

## cURL panel

The cURL command is synthesized at render time from the request's method, URL, headers and body in the
capture, plus the `Transmit:` facts line. Captures written by older writers that embedded a cURL block
are displayed from that embedded block instead. Because the command is built from the logged text, masked
values stay masked. See [logging-and-masking.md](logging-and-masking.md#curl-synthesis).

Cache captures produced by `CacheLog` have no URL or headers, so no cURL is synthesized for them.

## Toolbar

The page toolbar offers:

| Control | Purpose |
| --- | --- |
| Theme selector | Choose one of the built-in color themes (dark and light variants such as VS Code, One Dark Pro, Catppuccin Latte and others) |
| Font selector | Choose the monospace font |
| `wrap: on` | Toggle line wrapping |
| `expand all` | Expand or collapse all transactions |
| `open as raw` | Open the original log text |
| `copy as raw` | Copy the original log text |
| `save as raw` | Save the original log text |

Each section also has hover-revealed fold, copy and save buttons. The original log travels inside the
page, so the raw actions work offline.

## Browser preferences

The page stores the chosen theme, font and wrap mode in `localStorage` under
`restapi-log-theme`, `restapi-log-font` and `restapi-log-wrap`. Preferences are restored before the
first paint to avoid a flash of the default theme. If `localStorage` is unavailable (for example on some
`file://` origins), the page still works with defaults.

## Troubleshooting

| Symptom | Likely cause | Fix |
| --- | --- | --- |
| The log is shown as plain text | Content type is not `text/plain`, status is not 200, or the body is not recognized as a capture | Serve the capture as `text/plain` with status 200; check that it contains the request/response banners |
| The log downloads instead of rendering | `Content-Disposition` is set | Remove it for inline viewing, or use the viewer's raw actions |
| Nothing changes for large logs | Body exceeds `MaxContentBytes` | Raise `MaxContentBytes` |
| Unrelated text pages are inspected | `PathPrefixes` not set | Set `PathPrefixes` to the log paths |
| `%%Action%%` or `%%DateTime%%` visible | The inspector did not replace the placeholders | Replace them when writing the capture |
| Bodies shown flat instead of as trees | Body truncated or too large | Expected fallback; use `?raw` to inspect |

## Best practices

- Protect log endpoints with authentication and authorization; captures can contain business data even after masking.
- Set `PathPrefixes` on hosts that serve other plain-text content.
- Keep `MaxContentBytes` reasonable for your users' browsers.
- Keep the raw text reachable with `?raw` for audits and diffs.

See also: [Logging and masking](logging-and-masking.md) · [Architecture](architecture.md)
