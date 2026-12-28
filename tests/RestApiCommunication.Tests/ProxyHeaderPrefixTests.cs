using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RestApiCommunication.Client;
using RestApiCommunication.Constants;
using RestApiCommunication.Extensions;
using RestApiCommunication.Interfaces;
using RestApiCommunication.Model.Delegates;
using RestApiCommunication.Model.TransmitOptions;
using RestApiCommunication.Serializing;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Covers the relay-proxy headers: the default <c>x-proxy</c> prefix, a custom prefix set through
/// <see cref="RestApiProxyHeaderOptions.Prefix"/>, segment splitting for long targets, and the rule
/// that proxy headers never appear in the logged request headers.
/// </summary>
[Collection(ProxyHeaderPrefixTests.CollectionName)]
public class ProxyHeaderPrefixTests : IDisposable
{
    public const string CollectionName = "Proxy header prefix";

    public ProxyHeaderPrefixTests() => RestApiProxyHeaderOptions.Prefix = RestApiProxyHeaderOptions.DefaultPrefix;

    public void Dispose() => RestApiProxyHeaderOptions.Prefix = RestApiProxyHeaderOptions.DefaultPrefix;

    private sealed class RecordingInspector : IHttpMessageInspector
    {
        public Uri RequestUri { get; private set; }
        public List<(string Name, string Value)> Headers { get; } = [];
        public string LoggedRequestHeaders { get; private set; }

        public RestApiLowLevelTransmitDelegate CustomTransmitDelegate { get; set; }
        public RestApiLowLevelTransmitDelegateAsync CustomTransmitDelegateAsync { get; set; }

        public RecordingInspector()
        {
            CustomTransmitDelegateAsync = (request, _, _, _) =>
            {
                RequestUri = request.RequestUri;
                foreach (var (name, values) in request.Headers)
                    foreach (var value in values)
                        Headers.Add((name, value));
                LoggedRequestHeaders = request.GetMessageHttpHeaders();
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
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

        public Task<string> GetAsync(string url, RestApiTransmitAsyncOptions transmitOptions) =>
            GetDataAsync(null, url, transmitOptions);
    }

    private const string Target = "https://api.test.invalid/api/search?q=1";
    private const string Proxy = "https://proxy.test.invalid/relay";

    private static RestApiTransmitAsyncOptions Options() =>
        new((_, _, _) => Task.FromResult(string.Empty));

    private static string Encode(string url) => url.EncodeUrl();

    [Fact]
    public void The_default_prefix_is_x_proxy()
    {
        Assert.Equal("x-proxy", RestApiProxyHeaderOptions.DefaultPrefix);
        Assert.Equal("x-proxy", RestApiProxyHeaderOptions.Prefix);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_prefix_is_rejected(string prefix)
    {
        Assert.Throws<ArgumentException>(() => RestApiProxyHeaderOptions.Prefix = prefix);
        Assert.Equal("x-proxy", RestApiProxyHeaderOptions.Prefix);
    }

    [Fact]
    public async Task Without_a_proxy_no_proxy_header_is_sent()
    {
        var inspector = new RecordingInspector();
        var wrapper = new TestWrapper(inspector);
        using var options = Options();

        await wrapper.GetAsync(Target, options);

        Assert.Equal(Target, inspector.RequestUri.AbsoluteUri);
        Assert.DoesNotContain(inspector.Headers, h => h.Name.StartsWith("x-proxy", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task With_a_proxy_the_target_rides_in_the_default_x_proxy_header()
    {
        var inspector = new RecordingInspector();
        var wrapper = new TestWrapper(inspector) { ProxyUrl = Proxy };
        using var options = Options();

        await wrapper.GetAsync(Target, options);

        Assert.Equal(Proxy, inspector.RequestUri.AbsoluteUri);
        var header = Assert.Single(inspector.Headers, h => h.Name.Equals("x-proxy", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(Encode(Target), header.Value);
    }

    [Fact]
    public async Task A_custom_prefix_replaces_the_default_on_the_wire()
    {
        RestApiProxyHeaderOptions.Prefix = "x-relay";
        var inspector = new RecordingInspector();
        var wrapper = new TestWrapper(inspector) { ProxyUrl = Proxy };
        using var options = Options();

        await wrapper.GetAsync(Target, options);

        var header = Assert.Single(inspector.Headers, h => h.Name.Equals("x-relay", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(Encode(Target), header.Value);
        Assert.DoesNotContain(inspector.Headers, h => h.Name.StartsWith("x-proxy", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_long_target_is_split_into_numbered_segment_headers()
    {
        var longTarget = "https://api.test.invalid/api/search?q=" + new string('a', 450);
        var inspector = new RecordingInspector();
        var wrapper = new TestWrapper(inspector) { ProxyUrl = Proxy };
        using var options = Options();

        await wrapper.GetAsync(longTarget, options);

        var segments = inspector.Headers
            .Where(h => h.Name.StartsWith("x-proxy-segments-", StringComparison.OrdinalIgnoreCase))
            .OrderBy(h => int.Parse(h.Name["x-proxy-segments-".Length..]))
            .ToList();
        var encoded = Encode(longTarget);
        Assert.Equal((encoded.Length + 199) / 200, segments.Count);
        Assert.All(segments, s => Assert.InRange(s.Value.Length, 1, 200));
        Assert.Equal(encoded, string.Concat(segments.Select(s => s.Value)));
        Assert.DoesNotContain(inspector.Headers, h => h.Name.Equals("x-proxy", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("x-proxy")]
    [InlineData("x-relay")]
    public async Task Proxy_headers_are_left_out_of_the_logged_request_headers(string prefix)
    {
        RestApiProxyHeaderOptions.Prefix = prefix;
        var inspector = new RecordingInspector();
        var wrapper = new TestWrapper(inspector) { ProxyUrl = Proxy };
        using var options = Options();

        await wrapper.GetAsync(Target, options);

        Assert.Contains(inspector.Headers, h => h.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(prefix, inspector.LoggedRequestHeaders ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Encode(Target), inspector.LoggedRequestHeaders ?? string.Empty, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("x-proxy", true)]
    [InlineData("X-PROXY-segments-0", true)]
    [InlineData("x-proxyish", true)]
    [InlineData("Accept", false)]
    [InlineData(null, false)]
    public void IsProxyHeader_matches_the_configured_prefix_case_insensitively(string name, bool expected)
    {
        Assert.Equal(expected, RestApiStringConstants.IsProxyHeader(name));
    }
}
