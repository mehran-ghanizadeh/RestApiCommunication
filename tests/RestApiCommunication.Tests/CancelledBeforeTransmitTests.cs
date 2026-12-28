using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RestApiCommunication.Client;
using RestApiCommunication.Enums;
using RestApiCommunication.Exceptions;
using RestApiCommunication.Interfaces;
using RestApiCommunication.Model;
using RestApiCommunication.Model.Delegates;
using RestApiCommunication.Model.TransmitOptions;
using RestApiCommunication.Serializing;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Covers the guard at the top of <c>RestApiClientAbstractWrapper.TransmitDataAsync</c> /
/// <c>TransmitMultipartAsync</c>: a call whose token is already signalled when it reaches the
/// transport does no work at all.
/// <para>
/// Why it exists: a fan-out arms every task's deadline at DISPATCH time, so on a batch larger than the
/// transport can drain the tail arrives here already cancelled. On 2026-09-08 one Booking hotel search
/// sent 7,939 calls and 1,208 of them each built a request, awaited two call-log file writes and
/// published a CallCounter row reporting 408 against Booking — for a request nobody sent.
/// </para>
/// </summary>
public class CancelledBeforeTransmitTests
{
    /// <summary>
    /// Counts inspector traffic. Any non-zero count means the guard let the call reach the logging and
    /// counter machinery, which is the whole cost this change removes.
    /// </summary>
    private sealed class CountingInspector : IHttpMessageInspector
    {
        public int BeforeSendCount { get; private set; }
        public int AfterReplyCount { get; private set; }

        public RestApiLowLevelTransmitDelegate CustomTransmitDelegate { get; set; }
        public RestApiLowLevelTransmitDelegateAsync CustomTransmitDelegateAsync { get; set; }

        public object BeforeSendRequest(string request) { BeforeSendCount++; return null; }
        public object BeforeSendRequest(string url, string request, string hostIp = null) { BeforeSendCount++; return null; }

        public Task<object> BeforeSendRequestAsync(string url, string request, string hostIp = null, CancellationToken cancellationToken = default)
        {
            BeforeSendCount++;
            return Task.FromResult<object>(null);
        }

        public Task<object> BeforeSendRequestAsync(string request, CancellationToken cancellationToken = default)
        {
            BeforeSendCount++;
            return Task.FromResult<object>(null);
        }

        public void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode) => AfterReplyCount++;
        public void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode, object correlationState) => AfterReplyCount++;

        public Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, CancellationToken cancellationToken = default)
        {
            AfterReplyCount++;
            return Task.CompletedTask;
        }

        public Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, object correlationState, CancellationToken cancellationToken = default)
        {
            AfterReplyCount++;
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// The smallest concrete wrapper: <c>RestApiClientAbstractWrapper</c> is abstract but declares no
    /// abstract members, so a test can drive the real transmit funnels without a remote service graph.
    /// </summary>
    private sealed class TestWrapper : RestApiClientAbstractWrapper
    {
        static TestWrapper() => RestApiJsonSettings.Use(new JsonSerializerSettings());

        public TestWrapper(IHttpMessageInspector inspector) => MessageInspector = inspector;

        public Task<string> PostAsync(string body, string url, RestApiTransmitAsyncOptions transmitOptions) =>
            TransmitDataAsync(body, url, transmitOptions, RestApiMethod.Post);

        public Task<string> SendMultipartAsync(HttpContent content, string url, RestApiTransmitAsyncOptions transmitOptions) =>
            TransmitMultipartAsync(content, url, transmitOptions, RestApiMethod.Post);
    }

    private const string Url = "https://api.test.invalid/api/v1/search";

    /// <summary>Transmit options carrying an already-cancelled caller token.</summary>
    private static RestApiTransmitAsyncOptions CancelledOptions()
    {
        var cts = new CancellationTokenSource();
        cts.Cancel();

        return new RestApiTransmitAsyncOptions((_, _, _) => Task.FromResult(string.Empty))
        {
            CancellationContext = new CancellationContext(cts.Token, timeout: null)
        };
    }

    /// <summary>Transmit options whose token can never be cancelled — the control case.</summary>
    private static RestApiTransmitAsyncOptions LiveOptions() =>
        new((_, _, _) => Task.FromResult(string.Empty));

    [Fact]
    public async Task A_cancelled_call_is_refused_before_it_costs_anything()
    {
        var inspector = new CountingInspector { CustomTransmitDelegateAsync = (_, _, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)) };
        var wrapper = new TestWrapper(inspector);
        using var transmitOptions = CancelledOptions();

        var thrown = await Record.ExceptionAsync(() => wrapper.PostAsync("{}", Url, transmitOptions));

        Assert.IsType<RestApiCancelledBeforeTransmitException>(thrown);
        // The point of the change: no log write, no counter row, no send.
        Assert.Equal(0, inspector.BeforeSendCount);
        Assert.Equal(0, inspector.AfterReplyCount);
    }

    [Fact]
    public async Task A_cancelled_multipart_call_is_refused_too()
    {
        var inspector = new CountingInspector { CustomTransmitDelegateAsync = (_, _, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)) };
        var wrapper = new TestWrapper(inspector);
        using var transmitOptions = CancelledOptions();
        using var content = new StringContent("{}");

        var thrown = await Record.ExceptionAsync(() => wrapper.SendMultipartAsync(content, Url, transmitOptions));

        Assert.IsType<RestApiCancelledBeforeTransmitException>(thrown);
        Assert.Equal(0, inspector.BeforeSendCount);
        Assert.Equal(0, inspector.AfterReplyCount);
    }

    [Fact]
    public async Task An_uncancelled_call_still_reaches_the_transport()
    {
        // The guard must not change the normal path: without this, a one-character slip in the
        // condition would silently refuse every remote service call in the solution.
        var inspector = new CountingInspector { CustomTransmitDelegateAsync = (_, _, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"ok\":true}") }) };
        var wrapper = new TestWrapper(inspector);
        using var transmitOptions = LiveOptions();

        await wrapper.PostAsync("{}", Url, transmitOptions);

        Assert.Equal(1, inspector.BeforeSendCount);
        Assert.Equal(1, inspector.AfterReplyCount);
    }

    [Fact]
    public void The_refusal_is_still_caught_as_a_timeout()
    {
        // Pins the inheritance decision. Three remote service BOOK paths catch RestApiTimeoutException and
        // answer Pending/OnRequest; deriving from it is what keeps their behaviour unchanged by this
        // PR. Correcting those paths is tracked separately — see the spec's out-of-scope section.
        // Assert.IsAssignableFrom, not Assert.IsType: the latter is an exact-type check in xUnit v3.
        var ex = new RestApiCancelledBeforeTransmitException("POST https://api.test.invalid/x");

        Assert.IsAssignableFrom<RestApiTimeoutException>(ex);
        Assert.Contains(nameof(RestApiCancelledBeforeTransmitException), ex.Message, StringComparison.Ordinal);
        Assert.Contains("cancelled before transmit", ex.Message, StringComparison.Ordinal);
    }
}
