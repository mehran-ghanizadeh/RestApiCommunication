using System.Threading;
using RestApiCommunication.Interfaces;
using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Client;

public static class RestApiClientHelper
{

    // A constant, not configuration. This used to be a hard-coded "4000" string that was
    // IsNullOrWhiteSpace-checked and int.Parse'd on every startup — the shape left behind when the
    // ConfigurationManager.AppSettings read behind it was removed, so the check could never fail and
    // the parse could never yield anything else. If this ever needs to vary per install it belongs in
    // the host application's configuration, not back here.
    //
    // 4000 permits is a backstop against unbounded queueing, not a throttle: the real per-request
    // deadline is owned by SendWithTimeoutAndCancellationAsync below.
    private const int MaxConcurrentRequestThreadsCount = 4000;
    private static readonly SemaphoreSlim maxConcurrentRequestThreadsSemaphore = new(MaxConcurrentRequestThreadsCount);

    // Process-global legacy knobs, set ONCE per process instead of on every outbound call. They steer
    // HttpWebRequest/WebClient only — for HttpClient on net10 they are no-ops, per the note below — so
    // re-assigning them per request was pure work, and it made process-wide state depend on whether a
    // REST call had happened yet. Kept rather than deleted so the remaining HttpWebRequest/WebClient
    // callers still observe the same values they do today.
    static RestApiClientHelper()
    {
        ServicePointManager.MaxServicePointIdleTime = 15_000;
        ServicePointManager.DefaultConnectionLimit = 100;
        // Pairs with ConnectionLeaseHandler on FX: lease forces socket retire, DnsRefreshTimeout
        // caps how long the next open trusts a cached DNS answer. No-op for HttpClient on NET10.
        ServicePointManager.DnsRefreshTimeout = 60_000;
    }

    public static async Task<HttpResponseMessage> SendWithTimeoutAndCancellationAsync(
        this HttpClient client,
        HttpRequestMessage request,
        RestApiClientOptions clientOptions,
        RestApiBaseTransmitOptions transmitOptions)
    {
        var waitStartTime = DateTime.UtcNow;

        // Determine effective timeout (per request: transmit > client default)
        var effectiveTimeout = transmitOptions?.CancellationContext?.Timeout
                               ?? clientOptions?.TimeOut
                               ?? TimeSpan.FromSeconds(180); // fallback default

        // Linked CTS: user cancellation + hard timeout
        using var timeoutCts = new CancellationTokenSource(effectiveTimeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
            transmitOptions.CancellationToken,
            timeoutCts.Token);

        // The watchdog delay below gets its OWN child source so the finally can cancel it the instant the
        // send wins. Disposing a CancellationTokenSource does not cancel it, so an abandoned Task.Delay
        // kept its timer armed for the remainder of effectiveTimeout after every successful call — at any
        // real request rate, thousands of timers and Tasks pinned purely as garbage-in-waiting.
        // A child rather than linkedCts itself: cancelling linkedCts would also signal the token handed to
        // SendAsync, which could abort a ResponseHeadersRead body a caller is still streaming.
        using var watchdogCts = CancellationTokenSource.CreateLinkedTokenSource(linkedCts.Token);

        // Acquire the concurrency permit INSIDE the try so that a cancellation while queued
        // (saturated semaphore + a timeout timer that fires late under thread-pool starvation)
        // surfaces as a member of the RestApi family rather than a bare OperationCanceledException
        // ("A task was canceled"). Two locals, two different questions: `acquired` guards the finally
        // so we never release a permit we never took, and `transmitted` records whether SendAsync was
        // ever reached, which is what decides how a cancellation is classified below.
        var acquired = false;
        var transmitted = false;
        try
        {
            await maxConcurrentRequestThreadsSemaphore.WaitAsync(linkedCts.Token);
            acquired = true;
            var waitDuration = DateTime.UtcNow - waitStartTime;

            // If we already spent too long waiting on the semaphore → abort
            if (waitDuration >= effectiveTimeout)
                throw new RestApiSemaphoreOverflowTimeoutException(waitDuration, $"(SemaphoreOverflow) waitDuration >= effectiveTimeout :: {request.DescribeTarget()}");

            // Past this line the request is the transport's; nobody can prove it did not reach the
            // vendor, so any enclosing operation scope stops being "never transmitted". Marking
            // before the call rather than after is deliberate: a send that throws may still have
            // put bytes on the wire.
            RestApiTransmissionScope.MarkTransmitted();
            transmitted = true;

            // Kick off the send task
            var sendTask = client.SendAsync(request, transmitOptions?.CompletionOption ?? HttpCompletionOption.ResponseContentRead, linkedCts.Token);
            var delayTask = Task.Delay(effectiveTimeout, watchdogCts.Token);
            // Hard timeout enforcement (avoids ServicePoint queue hangs). This race — not the client-level
            // HttpClient.Timeout, which is now infinite — is what bounds a send that ignores its token.
            var completed = await Task.WhenAny(sendTask, delayTask);

            if (completed != sendTask)
            {
                var elapsed = DateTime.UtcNow - waitStartTime;
                timeoutCts.Cancel(); // try to kill request
                DiscardAbandonedSend(sendTask);

                // The watchdog losing the race does NOT mean the timer elapsed. It shares the caller's
                // token through watchdogCts, so a caller that gives up — on a web page,
                // HttpContext.RequestAborted when the browser leaves — completes it too, and that used to
                // read as "case 1" with a duration no configured timeout produces (in one production sample, 107 of 361 case-1
                // events over 7 days were under 10s, some under 0.1s).
                //
                // Told apart by ELAPSED time, not by delayTask.IsCanceled, which is true either way: on a
                // genuine timeout a timer started BEFORE the delay (timeoutCts, armed ahead of the
                // semaphore wait) fires first and cancels the delay through linkedCts. Nor by
                // timeoutCts.IsCancellationRequested or by the transmit token alone: that token usually
                // carries its own copy of the same timeout (CancellationContext), armed a little earlier
                // still, so on a genuine timeout it is often the transmit token that fires, just short
                // of effectiveTimeout. The 90% margin absorbs that head start.
                //
                // Same exception type on purpose: the request was handed to the transport either way, so
                // the remote service policies' "transmitted, outcome unknown" reading must not change. The
                // CallerCancelled flag is for the log writer only, which demotes it on an aborted request.
                if (elapsed < effectiveTimeout * CallerCancellationElapsedRatio
                    && transmitOptions?.CancellationToken.IsCancellationRequested == true)
                    throw new RestApiTimeoutException(elapsed, $"case 3: caller's token cancelled before the {FormatTimeout(effectiveTimeout)} timeout. :: {request.DescribeTarget()}")
                    {
                        CallerCancelled = true,
                    };

                throw new RestApiTimeoutException(elapsed, $"case 1: completed != sendTask. timeout {FormatTimeout(effectiveTimeout)} :: {request.DescribeTarget()}");
            }

            // Await result (unwrap exceptions)
            return await sendTask;
        }
        catch (OperationCanceledException)
        {
            var waited = DateTime.UtcNow - waitStartTime;

            if (transmitted)
                throw new RestApiTimeoutException(waited, $"case 2: OperationCanceledException occured. :: {request.DescribeTarget()}");

            // Cancelled before SendAsync was ever reached: the request was still queued on the
            // concurrency semaphore, so not one byte left the process. This — not the boundary race at
            // the waitDuration check above — is the dominant saturation path, and it is the case
            // the base client layer.WasNeverTransmitted exists to answer. That predicate reads the
            // distinction off the exception TYPE, so a plain RestApiTimeoutException here would make a
            // request that was never attempted indistinguishable from one the vendor may have received,
            // and the remote service policy would report Pending for a booking nobody was ever asked to make.
            throw new RestApiSemaphoreOverflowTimeoutException(waited, $"case 2: cancelled while queued on the semaphore. :: {request.DescribeTarget()}");
        }
        catch (HttpRequestException ex)
        {
            // Named, not just re-wrapped. This is the frame that turns a SocketException into a
            // RestApiException, and it used to record nothing at all — which is why 458 connection
            // failures a day across 15 flight and hotel call sites could be diagnosed no further than
            // "something upstream is down". The inner exception still carries the transport's own
            // message, and GetBaseException() still reaches the SocketException, so
            // LogService.HttpStatusCodeOf is unaffected.
            throw new RestApiException(request.DescribeTarget(), ex);
        }
        catch (HttpIOException ex)
        {
            // A response that STARTED arriving and then died mid-transfer -- "The response ended
            // prematurely. (ResponseEnded)". It has to be caught separately because HttpIOException
            // derives from IOException, NOT from HttpRequestException, so the catch above never saw it
            // and a truncated response escaped this method as a raw System.Net.Http.HttpIOException.
            //
            // That is not merely a logging problem. Every ambiguity guard downstream is typed on
            // RestApiException -- the base client layer.WasNeverTransmitted takes one, and
            // the base client layer's OrderTicket arm reports Success/Pending + NeedEmail for "anything that
            // actually reached the vendor … reporting failure risks abandoning a ticket that was
            // issued". An unwrapped HttpIOException skipped that machinery entirely and propagated to
            // FlightOrderService and QueueController, so a ticket order whose response was truncated
            // got no Pending status, no CheckBook warning mail and no custom message -- the exact
            // "issued at the remote service but not recorded locally" case.
            //
            // Wrapping is the correct answer rather than a guess: MarkTransmitted() has already run by
            // this point, and a response that began arriving proves the request reached the vendor.
            // The type is deliberately NOT added to IsNeverTransmittedFailure, so WasNeverTransmitted
            // stays false for it and the ambiguous outcome is preserved.
            throw new RestApiException(request.DescribeTarget(), ex);
        }
        finally
        {
            // Release the watchdog timer on every exit path — success, timeout, semaphore overflow or
            // transport failure — instead of leaving it armed until effectiveTimeout elapses.
            watchdogCts.Cancel();

            if (acquired)
                maxConcurrentRequestThreadsSemaphore.Release();
        }
    }

    /// <summary>
    /// Below this fraction of the effective timeout, a watchdog win with the caller's token cancelled is
    /// reported as the caller giving up ("case 3") rather than as a timeout ("case 1").
    /// </summary>
    private const double CallerCancellationElapsedRatio = 0.9;

    // Whole milliseconds: integer formatting reads the same under every culture, which the base
    // exception's "{TotalSeconds} seconds" does not.
    private static string FormatTimeout(TimeSpan timeout) => $"{(long)timeout.TotalMilliseconds} ms";

    /// <summary>
    /// Reclaims a send the timeout branch walked away from.
    /// <para>
    /// That branch throws while the send is still in flight, so nothing observes its outcome. If the
    /// response arrives anyway — a deadline that fired just as the reply landed — it owns a pooled
    /// connection that only finalization would return; if the send faults instead, its exception is
    /// unobserved. This disposes the one and observes the other.
    /// </para>
    /// </summary>
    private static void DiscardAbandonedSend(Task<HttpResponseMessage> sendTask) =>
        _ = sendTask.ContinueWith(static t =>
            {
                if (t.Status == TaskStatus.RanToCompletion)
                    t.Result.Dispose();
                else
                    _ = t.Exception; // touching it marks the fault observed
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}