using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using RestApiCommunication.Client;
using RestApiCommunication.Exceptions;
using RestApiCommunication.Model;
using RestApiCommunication.Model.TransmitOptions;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Covers how <c>RestApiClientHelper.SendWithTimeoutAndCancellationAsync</c> names a send its watchdog
/// walked away from. A caller that gave up (the browser leaving, via
/// <c>HttpContext.RequestAborted</c>) used to be reported as "case 1" — a timeout — with a duration no
/// configured timeout produces. It is now "case 3", told apart by elapsed time, and keeps the same
/// exception type so the remote service policies still read it as "transmitted, outcome unknown".
/// </summary>
public class WatchdogTimeoutClassificationTests
{
    /// <summary>
    /// A handler that ignores its token and never answers, so the watchdog — not the send — always
    /// completes first, whichever token fired. That is the path both cases take. <paramref name="onSend"/>
    /// runs when the request reaches it, i.e. once the helper has marked the request transmitted.
    /// </summary>
    private sealed class NeverAnsweringHandler(Action onSend) : HttpMessageHandler
    {
        private readonly TaskCompletionSource<HttpResponseMessage> _pending =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            onSend?.Invoke();
            return _pending.Task;
        }

        public void Release() => _pending.TrySetCanceled();
    }

    private static async Task<Exception> SendAsync(CancellationToken callerToken, TimeSpan timeout, Action onSend = null)
    {
        var handler = new NeverAnsweringHandler(onSend);
        using var client = new HttpClient(handler);
        using var transmitOptions = new RestApiTransmitAsyncOptions((_, _, _) => Task.FromResult(string.Empty))
        {
            CancellationContext = CancellationContext.CreateMergedCancellationContext(callerToken, timeout),
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.test.invalid/api/v1/book");

        try
        {
            return await Assert.ThrowsAnyAsync<Exception>(() =>
                client.SendWithTimeoutAndCancellationAsync(request, new RestApiClientOptions(transmitOptions), transmitOptions));
        }
        finally
        {
            handler.Release();
        }
    }

    /// <summary>
    /// A genuine timeout stays "case 1" and now names the configured timeout, so a remote service whose
    /// RequestTimeOut is set to ~2 s is visible from the log alone.
    /// </summary>
    [Fact]
    public async Task A_send_that_outlives_its_timeout_is_case_1_and_names_the_timeout()
    {
        // 3 s, not 1 s: the merged context's timer starts before the watchdog's clock, and on a cold
        // first run that head start alone exceeded 10% of a 1 s timeout and read as "case 3".
        var thrown = await SendAsync(CancellationToken.None, TimeSpan.FromSeconds(3));

        var timeout = Assert.IsType<RestApiTimeoutException>(thrown);
        Assert.Contains("case 1", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("timeout 3000 ms", thrown.Message, StringComparison.Ordinal);
        Assert.False(timeout.CallerCancelled);
    }

    /// <summary>
    /// The caller giving up early is "case 3", not a timeout — and keeps the exact same type, because
    /// the request had already been handed to the transport.
    /// </summary>
    [Fact]
    public async Task A_caller_that_cancels_early_is_case_3_with_the_same_type()
    {
        using var callerCts = new CancellationTokenSource();

        // The caller's 200 ms starts when the request reaches the transport, not before the call: armed up
        // front, it ran out on a loaded CI agent before the helper reached its semaphore, and a cancel there
        // is correctly "case 2: never transmitted" (RestApiSemaphoreOverflowTimeoutException), not case 3.
        var thrown = await SendAsync(callerCts.Token, TimeSpan.FromSeconds(30),
            onSend: () => callerCts.CancelAfter(TimeSpan.FromMilliseconds(200)));

        var timeout = Assert.IsType<RestApiTimeoutException>(thrown);
        Assert.Contains("case 3", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("30000 ms", thrown.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("case 1", thrown.Message, StringComparison.Ordinal);
        // Card 86eytf4dx: the flag is what lets the log writer demote it on an aborted request.
        Assert.True(timeout.CallerCancelled);
    }
}
