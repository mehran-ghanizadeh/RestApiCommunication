using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using RestApiCommunication.LogViewer;
using Xunit;

namespace RestApiCommunication.Tests;

public class LogHtmlMiddlewareTests
{
    [Fact]
    public async Task Rewrites_a_capture_to_html()
    {
        var result = await RunAsync(SampleLogs.TwoTransactions);

        Assert.Equal("text/html; charset=utf-8", result.ContentType);
        Assert.StartsWith("<!DOCTYPE html>", result.Body, StringComparison.Ordinal);
        Assert.Contains("<details class=\"bk rs s5\"", result.Body, StringComparison.Ordinal);
    }

    /// <summary>
    /// The exact URL shape WebSite's "Show" links use —
    /// <c>/Developer/Log/{Zone}LogFile/{id}/{machineName:base64}/{path:base64}</c>. Those links
    /// need no change to route through this middleware: detection is by content, so the action keeps
    /// returning text/plain and the rewrite happens on the way out.
    /// </summary>
    [Theory]
    [InlineData("/Developer/Log/FlightLogFile/11337336072/SE9TVC0yLUE=/RmxpZ2h0XDIwMjYtMDgtMDNcRXhhbXBsZVxTYW1wbGUgQWlybGluZS0yNzBcRmxpZ2h0IFNlYXJjaFxcQVBQMDAzOTY1XFxzYW1wbGUudXNlclxcMTNfNTVfNTJfMTE5MC1lZDc1NzIwYy0yMmRlLTRiMmMtOGNjZC1iMDc0ZTUwOWQyMjUuZGF0YQ==")]
    [InlineData("/Developer/Log/HotelLogFile/1/SE9TVC0yLUE=/SG90ZWw=")]
    [InlineData("/Developer/Log/RailLogFile/2/SE9TVC0yLUE=/UmFpbA==")]
    public async Task Rewrites_the_developer_log_show_links(string path)
    {
        var result = await RunAsync(SampleLogs.TwoTransactions, path: path);

        Assert.Equal("text/html; charset=utf-8", result.ContentType);
        Assert.StartsWith("<!DOCTYPE html>", result.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Serves_the_original_bytes_for_the_open_as_raw_link()
    {
        // What the "open as raw" anchor points at on a served page.
        var result = await RunAsync(
            SampleLogs.TwoTransactions,
            path: "/Developer/Log/FlightLogFile/11337336072/SE9TVC0yLUE=/RmxpZ2h0",
            queryString: "?raw=1");

        Assert.Equal(SampleLogs.TwoTransactions, result.Body);
        Assert.Equal("text/plain; charset=utf-8", result.ContentType);
    }

    [Fact]
    public async Task Clears_content_length_when_rewriting()
    {
        var result = await RunAsync(SampleLogs.TwoTransactions);

        // Recomputing it would be wrong below response compression; without it the server chunks.
        Assert.Null(result.ContentLength);
    }

    [Theory]
    [InlineData("?raw=1")]
    [InlineData("?raw=true")]
    [InlineData("?raw")]
    public async Task Returns_the_original_bytes_when_raw_is_requested(string queryString)
    {
        var result = await RunAsync(SampleLogs.TwoTransactions, queryString: queryString);

        Assert.Equal(SampleLogs.TwoTransactions, result.Body);
        Assert.Equal("text/plain; charset=utf-8", result.ContentType);
    }

    [Fact]
    public async Task Still_rewrites_when_raw_is_explicitly_off()
    {
        var result = await RunAsync(SampleLogs.TwoTransactions, queryString: "?raw=0");

        Assert.Equal("text/html; charset=utf-8", result.ContentType);
    }

    [Fact]
    public async Task Passes_through_text_that_is_not_a_capture()
    {
        var result = await RunAsync("Empty Log");

        Assert.Equal("Empty Log", result.Body);
        Assert.Equal("text/plain; charset=utf-8", result.ContentType);
    }

    [Fact]
    public async Task Passes_through_a_download()
    {
        // The *LogFileDownload actions must keep handing back a real .txt.
        var result = await RunAsync(
            SampleLogs.TwoTransactions,
            configureResponse: response => response.Headers.ContentDisposition = "attachment; filename=1.txt");

        Assert.Equal(SampleLogs.TwoTransactions, result.Body);
    }

    [Fact]
    public async Task Passes_through_an_already_encoded_body()
    {
        var result = await RunAsync(
            SampleLogs.TwoTransactions,
            configureResponse: response => response.Headers.ContentEncoding = "gzip");

        Assert.Equal(SampleLogs.TwoTransactions, result.Body);
    }

    [Fact]
    public async Task Passes_through_a_non_200()
    {
        var result = await RunAsync(SampleLogs.TwoTransactions, statusCode: StatusCodes.Status500InternalServerError);

        Assert.Equal(SampleLogs.TwoTransactions, result.Body);
        Assert.Equal(StatusCodes.Status500InternalServerError, result.StatusCode);
    }

    [Fact]
    public async Task Passes_through_a_non_text_content_type()
    {
        var result = await RunAsync(SampleLogs.TwoTransactions, contentType: "application/json");

        Assert.Equal(SampleLogs.TwoTransactions, result.Body);
    }

    [Fact]
    public async Task Passes_through_a_body_over_the_size_ceiling()
    {
        var result = await RunAsync(SampleLogs.TwoTransactions, options: new LogHtmlOptions { MaxContentBytes = 64 });

        Assert.Equal(SampleLogs.TwoTransactions, result.Body);
    }

    [Fact]
    public async Task Does_not_buffer_a_post()
    {
        var result = await RunAsync(SampleLogs.TwoTransactions, method: "POST");

        Assert.Equal(SampleLogs.TwoTransactions, result.Body);
        Assert.Equal("text/plain; charset=utf-8", result.ContentType);
    }

    [Fact]
    public async Task Ignores_paths_outside_the_configured_prefixes()
    {
        var options = new LogHtmlOptions { PathPrefixes = ["/Developer/Log"] };

        var inside = await RunAsync(SampleLogs.TwoTransactions, path: "/Developer/Log/HotelLogFile/1/a/b", options: options);
        var outside = await RunAsync(SampleLogs.TwoTransactions, path: "/Home/Index", options: options);

        Assert.Equal("text/html; charset=utf-8", inside.ContentType);
        Assert.Equal("text/plain; charset=utf-8", outside.ContentType);
    }

    [Fact]
    public async Task Discards_the_buffer_when_the_pipeline_throws()
    {
        var context = NewContext("/Developer/Log/HotelLogFile/1/a/b", "GET", null);
        var sink = new MemoryStream();
        context.Response.Body = sink;

        var middleware = new LogHtmlMiddleware(
            async ctx =>
            {
                ctx.Response.ContentType = "text/plain; charset=utf-8";
                await ctx.Response.Body.WriteAsync(Encoding.UTF8.GetBytes("half a response"));
                throw new InvalidOperationException("boom");
            },
            new LogHtmlOptions());

        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.Invoke(context));

        // The partial output must not be prepended to the error page an upstream handler will write.
        Assert.Equal(0L, sink.Length);
    }

    #region Harness

    private sealed record Result(string Body, string ContentType, long? ContentLength, int StatusCode);

    private static async Task<Result> RunAsync(
        string downstreamBody,
        string contentType = "text/plain; charset=utf-8",
        int statusCode = StatusCodes.Status200OK,
        string method = "GET",
        string queryString = null,
        string path = "/Developer/Log/HotelLogFile/1/a/b",
        Action<HttpResponse> configureResponse = null,
        LogHtmlOptions options = null)
    {
        var context = NewContext(path, method, queryString);
        var sink = new MemoryStream();
        context.Response.Body = sink;

        var middleware = new LogHtmlMiddleware(
            async ctx =>
            {
                ctx.Response.StatusCode = statusCode;
                ctx.Response.ContentType = contentType;
                configureResponse?.Invoke(ctx.Response);

                var bytes = Encoding.UTF8.GetBytes(downstreamBody);
                ctx.Response.ContentLength = bytes.Length;
                await ctx.Response.Body.WriteAsync(bytes);
            },
            options ?? new LogHtmlOptions());

        await middleware.Invoke(context);

        sink.Position = 0;
        using var reader = new StreamReader(sink, Encoding.UTF8);

        return new Result(
            await reader.ReadToEndAsync(),
            context.Response.ContentType,
            context.Response.ContentLength,
            context.Response.StatusCode);
    }

    private static DefaultHttpContext NewContext(string path, string method, string queryString)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;

        if (!string.IsNullOrEmpty(queryString))
            context.Request.QueryString = new QueryString(queryString);

        return context;
    }

    #endregion Harness
}
