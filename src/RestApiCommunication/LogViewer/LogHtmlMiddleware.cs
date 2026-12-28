using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace RestApiCommunication.LogViewer;

/// <summary>
/// Options for <see cref="LogHtmlMiddleware"/>.
/// </summary>
public sealed class LogHtmlOptions
{
    /// <summary>
    /// Responses larger than this pass through untouched. The rendered document is several times the
    /// size of its source, so the ceiling is what keeps a pathological capture from being turned into
    /// a DOM the browser cannot lay out.
    /// </summary>
    public long MaxContentBytes { get; set; } = 8 * 1024 * 1024;

    /// <summary>
    /// Restricts the middleware to these path prefixes (e.g. <c>"/Developer/Log"</c>). Null or empty —
    /// the default — considers every path, which is what makes existing log endpoints light up with no
    /// registration. Set it on a host that serves a lot of unrelated <c>text/plain</c>.
    /// </summary>
    public string[] PathPrefixes { get; set; }

    /// <summary>
    /// Query key that returns the original bytes. Present with any value other than <c>0</c>/<c>false</c>
    /// bypasses the middleware entirely.
    /// </summary>
    public string BypassQueryKey { get; set; } = "raw";
}

/// <summary>
/// Rewrites a plain-text remote service / public-API capture into the colorized HTML produced by
/// <see cref="LogHtmlRenderer"/>.
/// </summary>
/// <remarks>
/// Detection is by <b>content</b>, not by route: any <c>text/plain</c> 200 whose body sniffs as one of
/// these captures is rewritten. That is what lets every existing endpoint — the eight
/// <c>{Zone}LogFile</c> actions on WebSite's <c>LogController</c> and anything equivalent
/// elsewhere — light up from one <c>UseLogHtml()</c> call, with no change to any call site.
/// <para>
/// <b>It fails open in every direction.</b> A non-200, an attachment, an encoded body, an oversized
/// body, an unrecognized body, or a renderer exception all fall through to the untouched bytes. A log
/// view that breaks is worse than a log view that is plain.
/// </para>
/// </remarks>
public sealed class LogHtmlMiddleware(RequestDelegate next, LogHtmlOptions options)
{
    private const string PlainTextContentType = "text/plain";
    private const string HtmlContentType = "text/html; charset=utf-8";

    public async Task Invoke(HttpContext context)
    {
        if (!ShouldInspect(context))
        {
            await next(context);
            return;
        }

        var originalBody = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;

        try
        {
            await next(context);
        }
        catch
        {
            // Discard the buffer. Nothing reached the real stream, so the response has not started and
            // an upstream exception handler can still write a clean error page — but only if the partial
            // bytes this failed pipeline produced are not prepended to it.
            context.Response.Body = originalBody;
            throw;
        }

        context.Response.Body = originalBody;
        await WriteAsync(context, buffer, originalBody);
    }

    /// <summary>Cheap pre-check, before the pipeline runs — this is what avoids buffering almost everything.</summary>
    private bool ShouldInspect(HttpContext context)
    {
        var request = context.Request;

        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
            return false;

        if (IsBypassRequested(request))
            return false;

        var prefixes = options.PathPrefixes;
        if (prefixes is null || prefixes.Length == 0)
            return true;

        foreach (var prefix in prefixes)
            if (!string.IsNullOrEmpty(prefix) &&
                request.Path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase))
                return true;

        return false;
    }

    private bool IsBypassRequested(HttpRequest request)
    {
        if (string.IsNullOrEmpty(options.BypassQueryKey))
            return false;

        if (!request.Query.TryGetValue(options.BypassQueryKey, out var values))
            return false;

        // "?raw" on its own means yes; only an explicit 0/false means no.
        var value = values.ToString();
        return !string.Equals(value, "0", StringComparison.Ordinal)
            && !string.Equals(value, "false", StringComparison.OrdinalIgnoreCase);
    }

    private async Task WriteAsync(HttpContext context, MemoryStream buffer, Stream originalBody)
    {
        var html = TryRender(context, buffer);

        if (html is null)
        {
            buffer.Position = 0;
            await buffer.CopyToAsync(originalBody);
            return;
        }

        var bytes = Encoding.UTF8.GetBytes(html);

        context.Response.ContentType = HtmlContentType;
        // Cleared rather than recomputed: when this middleware sits below response compression the
        // original stream re-encodes these bytes, so any length set here would be a lie. Without the
        // header the server chunks, which is correct either way.
        context.Response.ContentLength = null;

        await originalBody.WriteAsync(bytes);
    }

    /// <summary>The rendered document, or null meaning "pass the original bytes through".</summary>
    private string TryRender(HttpContext context, MemoryStream buffer)
    {
        var response = context.Response;

        if (response.HasStarted)
            return null;

        if (response.StatusCode != StatusCodes.Status200OK)
            return null;

        if (buffer.Length == 0 || buffer.Length > options.MaxContentBytes)
            return null;

        if (response.ContentType is not { } contentType ||
            !contentType.StartsWith(PlainTextContentType, StringComparison.OrdinalIgnoreCase))
            return null;

        // An attachment is a download: the *LogFileDownload actions must keep delivering a .txt.
        if (response.Headers.ContainsKey(HeaderNames.ContentDisposition))
            return null;

        // Already-encoded bytes cannot be read back as text.
        if (response.Headers.ContainsKey(HeaderNames.ContentEncoding))
            return null;

        var text = Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);

        // A BOM would sit in front of the file header and defeat the sniff test.
        if (text.Length > 0 && text[0] == '\uFEFF')
            text = text[1..];

        if (!LogHtmlRenderer.IsLogCapture(text))
            return null;

        try
        {
            return LogHtmlRenderer.Render(text);
        }
        catch
        {
            return null;
        }
    }
}

public static class LogHtmlMiddlewareExtensions
{
    /// <summary>
    /// Renders plain-text remote service / public-API captures as colorized HTML. Place it downstream of
    /// authentication and authorization, and upstream of the endpoints that serve the logs.
    /// </summary>
    public static IApplicationBuilder UseLogHtml(this IApplicationBuilder app) =>
        app.UseLogHtml(configure: null);

    /// <inheritdoc cref="UseLogHtml(IApplicationBuilder)"/>
    public static IApplicationBuilder UseLogHtml(this IApplicationBuilder app, Action<LogHtmlOptions> configure)
    {
        var options = new LogHtmlOptions();
        configure?.Invoke(options);

        return app.UseMiddleware<LogHtmlMiddleware>(options);
    }
}
