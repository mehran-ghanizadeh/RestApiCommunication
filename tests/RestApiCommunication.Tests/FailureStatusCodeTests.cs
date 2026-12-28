using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using RestApiCommunication.Client;
using RestApiCommunication.Enums;
using RestApiCommunication.Exceptions;
using RestApiCommunication.Interfaces;
using RestApiCommunication.Model;
using RestApiCommunication.Model.Delegates;
using RestApiCommunication.Model.TransmitOptions;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Covers <c>RestApiClient.ResolveFailureStatusCode</c> — the status a failed call hands the message
/// inspector, which is the only source of <c>CallCounter.HttpStatusCode</c> (the
/// <c>*CallCounter</c> tables' column, and the call-log grid's status filter).
/// <para>
/// A remote service that never answered used to leave that column NULL, indistinguishable from a row nothing
/// had filled in. These tests pin the four arms: our own deadline reports 408, a failed connection
/// reports 502, a response that arrived keeps its own status whatever threw afterwards, and a failure
/// with no honest code still reports nothing.
/// </para>
/// </summary>
public class FailureStatusCodeTests
{
    /// <summary>
    /// Records what the client reports instead of writing a remote service log. The transmit delegates are the
    /// seam <c>RestApiClient</c> already honours, so a test can fail a call without a socket.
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

        public void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode) => Statuses.Add(httpStatusCode);
        public void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode, object correlationState) => Statuses.Add(httpStatusCode);

        public Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, CancellationToken cancellationToken = default)
        {
            Statuses.Add(httpStatusCode);
            return Task.CompletedTask;
        }

        public Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, object correlationState, CancellationToken cancellationToken = default)
        {
            Statuses.Add(httpStatusCode);
            return Task.CompletedTask;
        }
    }

    // A wrapper-less options graph: nothing here reaches the network, because every test replaces the
    // transmit step. The dummy TransmitAsync delegate is never invoked — RestApiClient drives the
    // low-level CustomTransmitDelegateAsync, not this one.
    private static RestApiTransmitAsyncOptions TransmitOptions() =>
        new((_, _, _) => Task.FromResult(string.Empty));

    private static RestApiRequest Request() =>
        new() { Url = "https://api.test.invalid/api/v1/search", Method = RestApiMethod.Post };

    /// <summary>Runs one call whose transmit step behaves as <paramref name="transmit"/> says.</summary>
    private static async Task<(RecordingInspector inspector, Exception thrown)> ExecuteAsync(RestApiLowLevelTransmitDelegateAsync transmit)
    {
        var inspector = new RecordingInspector { CustomTransmitDelegateAsync = transmit };
        using var transmitOptions = TransmitOptions();
        using var client = new RestApiClient(new RestApiClientOptions(transmitOptions), inspector);

        var thrown = await Record.ExceptionAsync(() => client.ExecuteAsync(Request(), transmitOptions, RestApiMethod.Post));

        return (inspector, thrown);
    }

    [Fact]
    public async Task Our_own_deadline_reports_request_timeout()
    {
        // The shape the remote service logs show: RestApiClientHelper's watchdog wins the race, so the send is
        // abandoned and no HTTP status ever exists.
        var (inspector, thrown) = await ExecuteAsync((_, _, _, _) =>
            throw new RestApiTimeoutException(TimeSpan.FromSeconds(10), "case 1: completed != sendTask."));

        Assert.IsType<RestApiTimeoutException>(thrown);
        Assert.Equal(HttpStatusCode.RequestTimeout, Assert.Single(inspector.Statuses));
    }

    [Fact]
    public async Task A_semaphore_overflow_timeout_reports_request_timeout_too()
    {
        // Subclass of RestApiTimeoutException — the type test must not be an equality check on the
        // concrete type, or the queue-saturation deadline goes back to writing NULL.
        var (inspector, thrown) = await ExecuteAsync((_, _, _, _) =>
            throw new RestApiSemaphoreOverflowTimeoutException(TimeSpan.FromSeconds(10)));

        Assert.IsType<RestApiSemaphoreOverflowTimeoutException>(thrown);
        Assert.Equal(HttpStatusCode.RequestTimeout, Assert.Single(inspector.Statuses));
    }

    [Fact]
    public async Task A_failed_connection_reports_bad_gateway()
    {
        // Connection refused / DNS / TLS: RestApiClientHelper wraps these as a bare RestApiException
        // over the HttpRequestException.
        var (inspector, thrown) = await ExecuteAsync((_, _, _, _) =>
            throw new RestApiException(new HttpRequestException("connection refused")));

        Assert.IsType<RestApiException>(thrown);
        Assert.Equal(HttpStatusCode.BadGateway, Assert.Single(inspector.Statuses));
    }

    [Fact]
    public async Task A_transport_failure_is_found_however_deeply_it_is_wrapped()
    {
        // Testing ex.InnerException alone would miss this: the socket error is two layers down, and a
        // response-handle policy retry can add another.
        var (inspector, _) = await ExecuteAsync((_, _, _, _) =>
            throw new RestApiException("transmit failed",
                new HttpRequestException("no such host",
                    new SocketException((int)SocketError.HostNotFound))));

        Assert.Equal(HttpStatusCode.BadGateway, Assert.Single(inspector.Statuses));
    }

    [Fact]
    public async Task The_other_timeout_arm_reports_request_timeout_too()
    {
        // RestApiClientHelper's second arm: the linked CTS cancels while queued on the semaphore, which it
        // rethrows as a RestApiTimeoutException rather than letting a bare OperationCanceledException out.
        var (inspector, _) = await ExecuteAsync((_, _, _, _) =>
            throw new RestApiTimeoutException(TimeSpan.FromSeconds(10), "case 2: OperationCanceledException occured."));

        Assert.Equal(HttpStatusCode.RequestTimeout, Assert.Single(inspector.Statuses));
    }

    [Fact]
    public async Task A_failure_with_no_honest_code_still_reports_no_status()
    {
        // Neither a deadline nor a connection problem — our own request handling threw before the send.
        // Inventing a status here would put a number in the column that describes nothing.
        var (inspector, thrown) = await ExecuteAsync((_, _, _, _) =>
            throw new InvalidOperationException("a validator threw before the send"));

        Assert.IsType<InvalidOperationException>(thrown);
        Assert.Null(Assert.Single(inspector.Statuses));
    }

    [Fact]
    public async Task A_response_that_arrived_keeps_its_own_status_when_something_throws_after_it()
    {
        // 500 with an empty body: the response is logged with its real status, then
        // RestApiEmptyResponseException throws and the catch logs again. Both must say 500 — no
        // synthesized code may ever overwrite a status the remote service actually sent.
        var (inspector, thrown) = await ExecuteAsync((_, _, _, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent(string.Empty) }));

        Assert.IsType<RestApiEmptyResponseException>(thrown);
        Assert.All(inspector.Statuses, status => Assert.Equal(HttpStatusCode.InternalServerError, status));
        Assert.NotEmpty(inspector.Statuses);
    }

    [Fact]
    public async Task An_empty_response_names_its_status_and_upstream_after_the_fixed_text()
    {
        // HttpClient sets RequestMessage on a real response; the seam has to do it by hand.
        var (_, thrown) = await ExecuteAsync((rq, _, _, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent(string.Empty), RequestMessage = rq }));

        var message = Assert.IsType<RestApiEmptyResponseException>(thrown).Message;
        Assert.StartsWith(new RestApiEmptyResponseException().Message, message); // prefix-matched by ErrorService
        Assert.Contains("HTTP 502 BadGateway", message);
        Assert.Contains("POST https://api.test.invalid/api/v1/search", message);
    }
}
