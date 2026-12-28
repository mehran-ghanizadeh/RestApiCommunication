using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using RestApiCommunication.Client;
using RestApiCommunication.Enums;
using RestApiCommunication.Interfaces;
using RestApiCommunication.Model;
using RestApiCommunication.Model.Delegates;
using RestApiCommunication.Model.TransmitOptions;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Covers <c>RestApiClient.ResolveReportedStatus</c> — the status a call that DID get a response hands the
/// message inspector, and therefore what lands in <c>CallCounter.HttpStatusCode</c>. The counterpart of
/// <see cref="FailureStatusCodeTests"/>, which covers the calls that never got a status at all.
/// <para>
/// A remote service that answers <c>200 OK</c> and puts the failure in its payload — ExampleAir replies 200 with
/// <c>{"status":"error","err":[{"code":59996}]}</c> when it rate-limits us — stored every rejected call in
/// the <c>*CallCounter</c> tables as a success, so the one column the call-log grid can filter on
/// could not name it. These tests pin the hook that lets such a remote service report the status the failure
/// deserves, and the two ways it must not misbehave: it is opt-in, and it can never fail the call.
/// </para>
/// </summary>
public class ReportedStatusResolverTests
{
    /// <summary>
    /// Records the status and the reply text handed to the inspector instead of writing a remote service log.
    /// </summary>
    private sealed class RecordingInspector : IHttpMessageInspector
    {
        public List<HttpStatusCode?> Statuses { get; } = [];

        public RestApiLowLevelTransmitDelegate CustomTransmitDelegate { get; set; }
        public RestApiLowLevelTransmitDelegateAsync CustomTransmitDelegateAsync { get; set; }

        public object BeforeSendRequest(string request) => null;
        public object BeforeSendRequest(string url, string request, string hostIp = null) => null;
        public Task<object> BeforeSendRequestAsync(string url, string request, string hostIp = null, CancellationToken cancellationToken = default) => Task.FromResult<object>(null);
        public Task<object> BeforeSendRequestAsync(string request, CancellationToken cancellationToken = default) => Task.FromResult<object>(null);

        public void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode) => Record(reply, httpStatusCode);
        public void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode, object correlationState) => Record(reply, httpStatusCode);

        public Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, CancellationToken cancellationToken = default)
        {
            Record(reply, httpStatusCode);
            return Task.CompletedTask;
        }

        public Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, object correlationState, CancellationToken cancellationToken = default)
        {
            Record(reply, httpStatusCode);
            return Task.CompletedTask;
        }

        /// <summary>The rendered reply of the last call — the remote service file log's own text.</summary>
        public string LastReply { get; private set; }

        private void Record(string reply, HttpStatusCode? httpStatusCode)
        {
            LastReply = reply;
            Statuses.Add(httpStatusCode);
        }
    }

    /// <summary>The ExampleAir rate-limit reply: HTTP 200, failure in the payload.</summary>
    private const string RateLimitedBody =
        """{"status":"error","err":[{"code":59996,"msg":"MRM (MAX Request per Minute) Happened , Try after A minute"}]}""";

    private static RestApiTransmitAsyncOptions TransmitOptions() =>
        new((_, _, _) => Task.FromResult(string.Empty));

    private const string Url = "https://api.test.invalid/api/v2/flight/FlightSearch";

    private static RestApiRequest Request() =>
        new() { Url = Url, Method = RestApiMethod.Post };

    /// <summary>
    /// A 200 answer carrying <paramref name="body"/>.
    /// </summary>
    /// <remarks>
    /// <c>RequestMessage</c> is set because <c>StatusCodeLine</c> reads the scheme off it to render the
    /// <c>"HTTPS/1.1 200 OK"</c> line. Without it <c>GetMessageHttpHeaders</c> swallows the NRE and returns
    /// no headers at all, which would quietly hollow out
    /// <see cref="The_reply_text_still_carries_the_status_line_the_remote_side_sent"/>.
    /// </remarks>
    private static HttpResponseMessage Answer(string body) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(body),
            RequestMessage = new HttpRequestMessage(HttpMethod.Post, Url)
        };

    /// <summary>Runs one call that answers 200 with <paramref name="body"/>, under <paramref name="resolver"/>.</summary>
    private static async Task<RecordingInspector> ExecuteAsync(string body, Func<string, HttpStatusCode, HttpStatusCode> resolver)
    {
        var inspector = new RecordingInspector
        {
            CustomTransmitDelegateAsync = (_, _, _, _) => Task.FromResult(Answer(body))
        };

        using var transmitOptions = TransmitOptions();
        transmitOptions.ReportedStatusResolver = resolver;

        using var client = new RestApiClient(new RestApiClientOptions(transmitOptions), inspector);
        await client.ExecuteAsync(Request(), transmitOptions, RestApiMethod.Post);

        return inspector;
    }

    [Fact]
    public async Task Without_a_resolver_the_status_the_remote_side_sent_is_reported()
    {
        // The default for every remote service but the ones that opt in. A hook that changed anything when unset
        // would rewrite six years of counter rows' meaning.
        var inspector = await ExecuteAsync(RateLimitedBody, resolver: null);

        Assert.Equal(HttpStatusCode.OK, Assert.Single(inspector.Statuses));
    }

    [Fact]
    public async Task A_resolver_reclassifies_a_body_error_away_from_200()
    {
        // The case the hook exists for: a rate-limited search is a capacity problem, and it is only visible
        // as a count over the status column.
        var inspector = await ExecuteAsync(RateLimitedBody, (body, sent) =>
            body.Contains("59996", StringComparison.Ordinal) ? HttpStatusCode.TooManyRequests : sent);

        Assert.Equal(HttpStatusCode.TooManyRequests, Assert.Single(inspector.Statuses));
    }

    [Fact]
    public async Task A_resolver_sees_the_response_body_and_the_status_the_remote_side_sent()
    {
        string observedBody = null;
        var observedStatus = default(HttpStatusCode);

        await ExecuteAsync(RateLimitedBody, (body, sent) =>
        {
            observedBody = body;
            observedStatus = sent;
            return sent;
        });

        Assert.Equal(RateLimitedBody, observedBody);
        Assert.Equal(HttpStatusCode.OK, observedStatus);
    }

    [Fact]
    public async Task A_healthy_reply_keeps_its_own_status_when_the_resolver_declines()
    {
        // The success path runs through the same delegate on every call, so "returns what it was given"
        // has to stay a no-op — not merely a different number.
        var inspector = await ExecuteAsync("""{"status":"success","err":[{"code":0}]}""", (_, sent) => sent);

        Assert.Equal(HttpStatusCode.OK, Assert.Single(inspector.Statuses));
    }

    [Fact]
    public async Task A_throwing_resolver_falls_back_to_the_real_status_and_does_not_fail_the_call()
    {
        // The resolver runs inside Execute's try. Letting it out would turn a bad status-mapping expression
        // into a failed remote service call — a metrics reclassification must never be able to fail a booking.
        var inspector = new RecordingInspector
        {
            CustomTransmitDelegateAsync = (_, _, _, _) => Task.FromResult(Answer(RateLimitedBody))
        };

        using var transmitOptions = TransmitOptions();
        transmitOptions.ReportedStatusResolver = (_, _) => throw new InvalidOperationException("malformed body");

        using var client = new RestApiClient(new RestApiClientOptions(transmitOptions), inspector);

        var thrown = await Record.ExceptionAsync(() => client.ExecuteAsync(Request(), transmitOptions, RestApiMethod.Post));

        Assert.Null(thrown);
        Assert.Equal(HttpStatusCode.OK, Assert.Single(inspector.Statuses));
    }

    [Fact]
    public async Task The_reply_text_still_carries_the_status_line_the_remote_side_sent()
    {
        // The reclassification is for the counter column only: the remote service FILE LOG is rendered from the
        // real response before the resolver runs, which is what makes a reclassified row auditable.
        var inspector = await ExecuteAsync(RateLimitedBody, (_, _) => HttpStatusCode.TooManyRequests);

        Assert.Contains("200", inspector.LastReply, StringComparison.Ordinal);
        Assert.DoesNotContain("429", inspector.LastReply, StringComparison.Ordinal);
    }

    [Fact]
    public void Cloning_the_options_carries_the_resolver()
    {
        // A response-handle policy re-executing the call clones the options; dropping the resolver there
        // would report the raw status for the attempt that actually completed.
        using var transmitOptions = TransmitOptions();
        transmitOptions.ReportedStatusResolver = (_, _) => HttpStatusCode.TooManyRequests;

        var clone = transmitOptions.Clone();

        Assert.NotNull(clone.ReportedStatusResolver);
        Assert.Equal(HttpStatusCode.TooManyRequests, clone.ReportedStatusResolver(string.Empty, HttpStatusCode.OK));
    }
}
