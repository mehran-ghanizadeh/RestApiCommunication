using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RestApiCommunication.Client;
using RestApiCommunication.Interfaces;
using RestApiCommunication.Model.Delegates;
using RestApiCommunication.Model.TransmitOptions;
using RestApiCommunication.Serializing;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Covers <c>RestApiClientAbstractWrapper.DeleteDataWithBodyAsync</c>: a DELETE whose content travels in
/// the request body, for a vendor that reads one.
/// <para>
/// Why it exists: <c>DeleteDataAsync</c> appends its content to the URL as a query string and sends no
/// body, which is what every remote service used it for until one vendor whose cancel
/// endpoints read a JSON body. Sent the old way each cancel left as <c>DELETE …/cancel?{"order_id":7}</c>
/// with nothing in it.
/// </para>
/// </summary>
public class DeleteWithBodyTests
{
    /// <summary>Records what reached the wire, and answers in place of the network.</summary>
    private sealed class RecordingInspector : IHttpMessageInspector
    {
        public HttpMethod Method { get; private set; }
        public Uri RequestUri { get; private set; }
        public string Body { get; private set; }
        public MediaTypeHeaderValue ContentType { get; private set; }

        public RestApiLowLevelTransmitDelegate CustomTransmitDelegate { get; set; }
        public RestApiLowLevelTransmitDelegateAsync CustomTransmitDelegateAsync { get; set; }

        public RecordingInspector()
        {
            CustomTransmitDelegateAsync = async (request, _, _, cancellationToken) =>
            {
                Method = request.Method;
                RequestUri = request.RequestUri;
                Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
                ContentType = request.Content?.Headers.ContentType;

                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"status\":true}") };
            };
        }

        public object BeforeSendRequest(string request) => null;
        public object BeforeSendRequest(string url, string request, string hostIp = null) => null;
        public Task<object> BeforeSendRequestAsync(string url, string request, string hostIp = null, CancellationToken cancellationToken = default) => Task.FromResult<object>(null);
        public Task<object> BeforeSendRequestAsync(string request, CancellationToken cancellationToken = default) => Task.FromResult<object>(null);

        public void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode) { }
        public void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode, object correlationState) { }
        public Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, object correlationState, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class TestWrapper : RestApiClientAbstractWrapper
    {
        static TestWrapper() => RestApiJsonSettings.Use(new JsonSerializerSettings());

        public TestWrapper(IHttpMessageInspector inspector) => MessageInspector = inspector;

        public Task<string> DeleteAsync(string content, string url, RestApiTransmitAsyncOptions transmitOptions) =>
            DeleteDataAsync(content, url, transmitOptions);

        public Task<string> DeleteWithBodyAsync(string content, string url, RestApiTransmitAsyncOptions transmitOptions) =>
            DeleteDataWithBodyAsync(content, url, transmitOptions);
    }

    private const string Url = "https://api.test.invalid/api/order/cancel";
    private const string Json = "{\"order_id\":7}";

    private static RestApiTransmitAsyncOptions Options() =>
        new((_, _, _) => Task.FromResult(string.Empty));

    [Fact]
    public async Task A_delete_with_body_sends_the_content_as_the_body()
    {
        var inspector = new RecordingInspector();
        var wrapper = new TestWrapper(inspector);
        using var transmitOptions = Options();

        var reply = await wrapper.DeleteWithBodyAsync(Json, Url, transmitOptions);

        Assert.Equal(HttpMethod.Delete, inspector.Method);
        Assert.Equal(Json, inspector.Body);
        // Nothing on the query string: the content went into the body and only there.
        Assert.Equal(Url, inspector.RequestUri.AbsoluteUri);
        // And the vendor's answer comes back as text, for the typed senders to deserialize.
        Assert.Equal("{\"status\":true}", reply);
    }

    [Fact]
    public async Task A_delete_with_body_declares_json_without_a_charset()
    {
        // The same header a POST sends: RestApiRequest drops the charset StringContent adds, and a
        // vendor that accepts the POSTs has only ever seen the bare media type.
        var inspector = new RecordingInspector();
        var wrapper = new TestWrapper(inspector);
        using var transmitOptions = Options();

        await wrapper.DeleteWithBodyAsync(Json, Url, transmitOptions);

        Assert.Equal("application/json", inspector.ContentType?.MediaType);
        Assert.Null(inspector.ContentType?.CharSet);
    }

    [Fact]
    public async Task A_plain_delete_still_puts_its_content_on_the_query_string()
    {
        // The control: nine remote service clients send DELETE through DeleteDataAsync and depend on this.
        var inspector = new RecordingInspector();
        var wrapper = new TestWrapper(inspector);
        using var transmitOptions = Options();

        await wrapper.DeleteAsync("a=1", Url, transmitOptions);

        Assert.Equal(HttpMethod.Delete, inspector.Method);
        Assert.Equal("?a=1", inspector.RequestUri.Query);
        Assert.Null(inspector.Body);
    }

    [Fact]
    public async Task A_delete_with_body_keeps_its_body_behind_the_proxy()
    {
        // With a proxy the request URI is swapped for the proxy's and the real target rides in a header.
        // The body has to make the same trip.
        var inspector = new RecordingInspector();
        var wrapper = new TestWrapper(inspector) { ProxyUrl = "https://proxy.test.invalid/relay" };
        using var transmitOptions = Options();

        await wrapper.DeleteWithBodyAsync(Json, Url, transmitOptions);

        Assert.Equal("https://proxy.test.invalid/relay", inspector.RequestUri.AbsoluteUri);
        Assert.Equal(HttpMethod.Delete, inspector.Method);
        Assert.Equal(Json, inspector.Body);
    }
}
