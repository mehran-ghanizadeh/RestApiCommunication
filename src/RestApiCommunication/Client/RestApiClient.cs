using System.Diagnostics;
using System.Threading;
using RestApiCommunication.Exceptions.ExceptionHandlePolicy;
using RestApiCommunication.Extensions;
using RestApiCommunication.Model;
using RestApiCommunication.Model.ResponseHandlePolicies;
using RestApiCommunication.Model.ResponseHandlePolicies.Redirect;
using RestApiCommunication.Model.ResponseHandlePolicies.UnauthorizedAccess;
using RestApiCommunication.Model.TransmitOptions;
using RestApiCommunication.Utilities;

namespace RestApiCommunication.Client;

#nullable enable
public class RestApiClient : IDisposable
{
    private HttpClient Client { get; }
    public RestApiClientOptions Options { get; }
    internal IHttpMessageInspector MessageInspector { get; }
    internal object? CorrelationState { get; private set; }


    public RestApiClient(RestApiClientOptions options, IHttpMessageInspector messageInspector)
    {
        MessageInspector = messageInspector;
        Options = options;
        Client = RestApiHttpClientFactory.CreateClient(Options);
    }

    #region Execute
    public RestApiResponse Execute(RestApiRequest request, RestApiTransmitOptions? transmitOptions, RestApiMethod method)
    {
        // Stays null until a response is actually received, so the catch logs the real status when one
        // exists (e.g. empty-body or policy-exhaustion throws). For a pre-response failure there is no
        // HTTP status to report and ResolveFailureStatusCode decides what to log in its place.
        HttpStatusCode? lastStatusCode = null;
        HttpResponseMessage? rs = null;
        try
        {
            transmitOptions?.CustomActionAfterSerialization?.Invoke(request);
            transmitOptions?.CustomValidatorAfterSerialization?.Invoke(request.Content);

            var (rq, urlBeforeProxifying, materializedRequestBody) = request.ToInternalHttpRequestMessage(Options, method);
            OnBeforeRequest(rq, urlBeforeProxifying, materializedRequestBody);
            request.OnBeforeRequest?.Invoke(rq);

            rs = MessageInspector.CustomTransmitDelegate?.Invoke(rq, Options, transmitOptions)
                ?? Client.SendWithTimeoutAndCancellationAsync(rq, Options, transmitOptions).RunSync();

            lastStatusCode = rs.StatusCode;

            //if (rs.Headers.TryGetValues("Set-Cookie", out var values))
            //    _handler.CookieContainer.AddCookies(new Uri(request.Url), values);

            var skipBodyRead = transmitOptions?.CompletionOption == HttpCompletionOption.ResponseHeadersRead;

            // Decode the body ONCE and hand the same string to the log dump and the typed response.
            // Each read is a full byte[] + string copy of the payload — on a multi-MB remote service response
            // both land on the LOH — and this path used to do it twice per call, every call.
            string? materializedBody = skipBodyRead ? null : rs.Content.GetContentAsString(transmitOptions?.ResponseEncoding);

            OnAfterResponse(rs, materializedBody, skipBodyRead, transmitOptions);
            request.OnAfterResponse?.Invoke(rs);

            var response = RestApiResponse
                .FromInternalHttpResponseMessage(rs, materializedBody)
                .ApplyResponseHandlePolicy(request, transmitOptions, execute: (options) => Execute(request, options, method));

            transmitOptions?.CustomValidatorBeforeDeserialization?.Invoke(response.Content);
            transmitOptions?.CustomActionBeforeDeserialization?.Invoke(response);

            return (true) switch
            {
                _ when !skipBodyRead && string.IsNullOrEmpty(response.Content) &&
                ((transmitOptions?.ThrowErrorOnEmptyResponse ?? true) || transmitOptions.ExceptionHandlePolicy is RestApiExceptionHandlePolicyThrowException)
                    => throw new RestApiEmptyResponseException(request.Content, response.StatusCode, response.RequestTarget),
                _
                    => response
            };
        }
        catch (Exception ex)
        {
            MessageInspector.AfterReceiveReply($"Exception :: {ex}{br2}{ex.InnerException?.ToString()}", ResolveFailureStatusCode(lastStatusCode, ex), CorrelationState);
            throw;
        }
        finally
        {
            DisposeResponse(rs);
        }
    }

    public async Task<RestApiResponse> ExecuteAsync(RestApiRequest request, RestApiTransmitAsyncOptions? transmitOptions, RestApiMethod method)
    {
        // Stays null until a response is actually received, so the catch logs the real status when one
        // exists (e.g. empty-body or policy-exhaustion throws). For a pre-response failure there is no
        // HTTP status to report and ResolveFailureStatusCode decides what to log in its place.
        HttpStatusCode? lastStatusCode = null;
        HttpResponseMessage? rs = null;
        try
        {
            transmitOptions?.CustomActionAfterSerialization?.Invoke(request);
            transmitOptions?.CustomValidatorAfterSerialization?.Invoke(request.Content);

            var (rq, urlBeforeProxifying, materializedRequestBody) = await request.ToInternalHttpRequestMessageAsync(Options, method, transmitOptions?.CancellationToken ?? CancellationToken.None);
            await OnBeforeRequestAsync(rq, urlBeforeProxifying, materializedRequestBody);
            request.OnBeforeRequest?.Invoke(rq);

            // Each path gates on its OWN delegate: the async path on CustomTransmitDelegateAsync, the sync
            // path (Execute) on CustomTransmitDelegate. Gating the async path on the sync delegate made
            // async-only wiring fall through to the network, and sync-only wiring NRE on the async invoke.
            var sendStartTimestamp = Stopwatch.GetTimestamp();

            rs = MessageInspector.CustomTransmitDelegateAsync is not null
                ? await MessageInspector.CustomTransmitDelegateAsync(rq, Options, transmitOptions)
                : null;
            rs ??= await Client.SendWithTimeoutAndCancellationAsync(rq, Options, transmitOptions);

            // Sampled only when a fan-out opened a RestApiCallTimingScope; a no-op otherwise.
            RestApiCallTimingScope.RecordSend(sendStartTimestamp);

            lastStatusCode = rs.StatusCode;

            //if (rs.Headers.TryGetValues("Set-Cookie", out var values))
            //    _handler.CookieContainer.AddCookies(new Uri(request.Url), values);

            var skipBodyRead = transmitOptions?.CompletionOption == HttpCompletionOption.ResponseHeadersRead;

            // Decode the body ONCE and hand the same string to the log dump and the typed response.
            // Each read is a full byte[] + string copy of the payload — on a multi-MB remote service response
            // both land on the LOH — and this path used to do it twice per call, every call.
            string? materializedBody = skipBodyRead
                ? null
                : await rs.Content.GetContentAsStringAsync(transmitOptions?.ResponseEncoding);

            await OnAfterResponseAsync(rs, materializedBody, skipBodyRead, transmitOptions);
            request.OnAfterResponse?.Invoke(rs);

            var response = await RestApiResponse
                .FromInternalHttpResponseMessage(rs, materializedBody)
                .ApplyResponseHandlePolicyAsync(request, transmitOptions, execute: (options) => ExecuteAsync(request, options, method));

            transmitOptions?.CustomValidatorBeforeDeserialization?.Invoke(response.Content);
            transmitOptions?.CustomActionBeforeDeserialization?.Invoke(response);

            return (true) switch
            {
                _ when !skipBodyRead && string.IsNullOrEmpty(response.Content) &&
                ((transmitOptions?.ThrowErrorOnEmptyResponse ?? true) || transmitOptions.ExceptionHandlePolicy is RestApiExceptionHandlePolicyThrowException)
                    => throw new RestApiEmptyResponseException(request.Content, response.StatusCode, response.RequestTarget),
                _
                    => response
            };
        }
        catch (Exception ex)
        {
            await MessageInspector.AfterReceiveReplyAsync($"Exception :: {ex}{br2}{ex.InnerException?.ToString()}", ResolveFailureStatusCode(lastStatusCode, ex), CorrelationState);
            throw;
        }
        finally
        {
            DisposeResponse(rs);
        }
    }

    /// <summary>
    /// Releases the transport response once this call has taken everything it needs from it.
    /// <para>
    /// Under the default <c>ResponseContentRead</c> the handler has already buffered the body and
    /// returned the connection, so this only frees the buffer earlier than the finalizer would. Under
    /// <c>ResponseHeadersRead</c> the body is never read, and without this the connection stays checked
    /// out of the pool until finalization — against <c>MaxConnectionsPerServer = int.MaxValue</c>, i.e.
    /// with no ceiling to make it visible.
    /// </para>
    /// <para>
    /// Safe because nothing outside this method keeps the message: <see cref="RestApiResponse"/> copies
    /// the body, encoding, status and headers it needs, the response-handle policies run on that copy,
    /// and a retry builds a brand-new request/response pair that disposes its own.
    /// </para>
    /// </summary>
    private static void DisposeResponse(HttpResponseMessage? rs) => rs?.Dispose();

    /// <summary>
    /// The status a failed call reports to the message inspector — which is where
    /// <c>CallCounter.HttpStatusCode</c> (the <c>*CallCounter</c> tables' column) comes from.
    /// </summary>
    /// <remarks>
    /// A response that arrived wins outright: its own status is the truth, whatever threw afterwards.
    /// So every code synthesized below describes a call that never got one.
    /// <para>
    /// With no response there is no status, and the column used to be left NULL — indistinguishable in
    /// the call-log grid from a row that was never filled in, and unfilterable. The two failures that
    /// can be named without guessing are named:
    /// <list type="bullet">
    /// <item><see cref="HttpStatusCode.RequestTimeout"/> (408) — OUR deadline elapsed
    /// (<see cref="RestApiTimeoutException"/>, including the queue-saturation subclass). 408 rather than
    /// the 504 that <c>Enums.Alert</c> uses for "no answer from the remote service/bank": a remote service really can
    /// send 504, and this column has to keep our own timeout apart from one it sent. 408 is the code
    /// <c>Enums.Alert</c> already spends on a deadline of ours (<c>Err0104004</c>, <c>Err0160036</c>).</item>
    /// <item><see cref="HttpStatusCode.BadGateway"/> (502) — the connection itself failed: refused, DNS,
    /// TLS. <c>RestApiClientHelper</c> wraps those as a <see cref="RestApiException"/> over an
    /// <see cref="HttpRequestException"/>, which is what <see cref="IsTransportFailure"/> looks for.</item>
    /// </list>
    /// </para>
    /// <para>
    /// Anything else pre-response — a serialization failure, a validator throwing before the send — has no
    /// honest code and still reports null. And because a remote service can send 408 or 502 itself, neither
    /// synthesized code PROVES it came from us: the log body names the exception when a row has to be
    /// settled individually. Persisting <c>CallCounterCompleted.IsTimeOut</c> as its own column is the
    /// only way to make that distinction hold in an aggregate.
    /// </para>
    /// </remarks>
    private static HttpStatusCode? ResolveFailureStatusCode(HttpStatusCode? lastStatusCode, Exception ex)
        => lastStatusCode ?? ex switch
        {
            // Timeout first. No RestApiTimeoutException ctor takes an inner exception today, so the two
            // arms cannot both match — the order is what keeps that true if one ever does: the deadline we
            // set is what a remote service's SLA is read against, whatever was in flight when it elapsed.
            RestApiTimeoutException        => HttpStatusCode.RequestTimeout,
            _ when IsTransportFailure(ex) => HttpStatusCode.BadGateway,
            _                             => null,
        };

    /// <summary>
    /// Whether the connection never came up, as opposed to a failure in our own request handling.
    /// </summary>
    /// <remarks>
    /// Walks the chain rather than testing <c>ex.InnerException</c>: the transport failure arrives wrapped
    /// (<c>RestApiException</c> over <see cref="HttpRequestException"/> over a <c>SocketException</c>), and a
    /// response-handle policy can add another layer on a retry. Reading it as a transport failure is safe
    /// only because a received status has already won by the time this runs — an
    /// <see cref="HttpRequestException"/> from reading the body of a response that DID arrive never reaches
    /// here, because that response set <c>lastStatusCode</c>.
    /// </remarks>
    private static bool IsTransportFailure(Exception? ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
            // HttpIOException as well as HttpRequestException: a response that died mid-transfer
            // ("ResponseEnded") derives from IOException, not from HttpRequestException, so it matched
            // neither arm of ResolveFailureStatusCode and left StatusCode NULL -- the exact
            // "indistinguishable in the call-log grid from a row that was never filled in, and
            // unfilterable" state this predicate exists to prevent. 502 is the honest code: with
            // ResponseContentRead the send itself throws, so no status was ever received; if a caller
            // used ResponseHeadersRead the real status already won via lastStatusCode.
            if (current is HttpRequestException or HttpIOException)
                return true;

        return false;
    }
    #endregion

    #region Log
    /// <param name="materializedBody">
    /// The request body as <c>ToInternalHttpRequestMessage</c> wrote it, so the dump does not decode
    /// the content back to rebuild a string it already has — the request-side counterpart of what
    /// <see cref="OnAfterResponse"/> has done since the response body stopped being read twice. Null
    /// when no shortcut applies, and the dump reads the content as before.
    /// </param>
    internal void OnBeforeRequest(HttpRequestMessage rq, string? requestUrl, string? materializedBody)
    {
#if DEBUG_ALSO_DUMP_RAW_OUTPUT
        // Resolve the body here rather than inside the raw hook: DumpToString does the same `??` read
        // when materializedBody is null, and doing it twice would be a second full byte[] + string copy
        // of the payload on every call — the exact cost the materialization shortcut exists to avoid.
        materializedBody ??= rq.Content?.GetContentAsString();
        MessageInspector.DumpRawRequestBody(materializedBody, rq.Content?.Headers.ContentType?.MediaType);
#endif
        var log = rq.DumpToString(Options, requestUrl, Client, materializedBody);
        CorrelationState = MessageInspector.BeforeSendRequest(log);
    }

    /// <param name="transmitOptions">
    /// Carried in only for <see cref="IRestApiTransmitOptions.ReportedStatusResolver"/> — the hook that lets
    /// a remote service answering <c>200 OK</c> with a failure in its payload report the status that failure
    /// deserves. The log below is still rendered from the real response.
    /// </param>
    internal void OnAfterResponse(HttpResponseMessage rs, string? materializedBody, bool bodyNotRead, RestApiBaseTransmitOptions? transmitOptions = null)
    {
#if DEBUG_ALSO_DUMP_RAW_OUTPUT
        // bodyNotRead means the caller asked for ResponseHeadersRead and there is no body to capture;
        // writing an empty file there would claim the remote service answered with nothing.
        if (!bodyNotRead)
            MessageInspector.DumpRawResponseBody(materializedBody, rs.Content?.Headers.ContentType?.MediaType);
#endif
        var log = rs.DumpToString(Options, materializedBody, bodyNotRead);
        MessageInspector.AfterReceiveReply(log, ResolveReportedStatus(rs.StatusCode, materializedBody, transmitOptions));
    }

    //==========================================================================================

    /// <inheritdoc cref="OnBeforeRequest"/>
    internal async Task OnBeforeRequestAsync(HttpRequestMessage rq, string? requestUrl, string? materializedBody)
    {
#if DEBUG_ALSO_DUMP_RAW_OUTPUT
        // Read without RunSync, for the same reason DumpToStringAsync exists: this runs on every
        // outbound call and must not block a threadpool thread. See OnBeforeRequest for the why of
        // resolving the body here instead of inside the hook.
        materializedBody ??= rq.Content is null ? null : await rq.Content.GetContentAsStringAsync();
        MessageInspector.DumpRawRequestBody(materializedBody, rq.Content?.Headers.ContentType?.MediaType);
#endif
        var log = await rq.DumpToStringAsync(Options, requestUrl, Client, materializedBody);
        CorrelationState = await MessageInspector.BeforeSendRequestAsync(log);
    }

    /// <inheritdoc cref="OnAfterResponse"/>
    internal Task OnAfterResponseAsync(HttpResponseMessage rs, string? materializedBody, bool bodyNotRead, RestApiBaseTransmitOptions? transmitOptions = null)
    {
#if DEBUG_ALSO_DUMP_RAW_OUTPUT
        // See OnAfterResponse.
        if (!bodyNotRead)
            MessageInspector.DumpRawResponseBody(materializedBody, rs.Content?.Headers.ContentType?.MediaType);
#endif
        var log = rs.DumpToString(Options, materializedBody, bodyNotRead);
        return MessageInspector.AfterReceiveReplyAsync(log, ResolveReportedStatus(rs.StatusCode, materializedBody, transmitOptions));
    }

    /// <summary>
    /// The status a call that DID get a response reports to the message inspector: the one the remote service sent,
    /// unless the call opted into a <see cref="IRestApiTransmitOptions.ReportedStatusResolver"/> that reads a
    /// failure out of the body.
    /// </summary>
    /// <remarks>
    /// The counterpart of <see cref="ResolveFailureStatusCode"/>, which covers the calls that never got a
    /// status at all. Both exist for the same reason: <c>CallCounter.HttpStatusCode</c> is the only field
    /// the call-log grid can filter on, so a failure it cannot name is a failure nobody can count.
    /// <para>
    /// A throwing resolver falls back to the real status instead of propagating. This runs inside
    /// <c>Execute</c>'s try, so letting it out would turn a bad status-mapping expression into a failed
    /// remote service call — and the transport is not the place a metrics decision gets to fail a booking.
    /// </para>
    /// </remarks>
    private static HttpStatusCode ResolveReportedStatus(HttpStatusCode statusSent, string? body, RestApiBaseTransmitOptions? transmitOptions)
    {
        if (transmitOptions?.ReportedStatusResolver is not { } resolve)
            return statusSent;

        try
        {
            return resolve(body, statusSent);
        }
        catch
        {
            return statusSent;
        }
    }
    #endregion

    #region Dispose
    public void Dispose()
    {
        // HttpClient is owned and pooled by RestApiHttpClientFactory; nothing to release per-instance.
        // IDisposable is kept so existing `using var client = new RestApiClient(...)` callers compile.
    }
    #endregion
}
