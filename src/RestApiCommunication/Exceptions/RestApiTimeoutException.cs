namespace RestApiCommunication.Exceptions;
public class RestApiTimeoutException(TimeSpan timeSpan, Type type, string message = "")
    : RestApiException(string.Concat($"{type.Name} :: request Timeout. {timeSpan.TotalSeconds} seconds", !string.IsNullOrWhiteSpace(message) ? $" :: {message}" : string.Empty))
{
    // Constructor with TimeSpan argument
    public RestApiTimeoutException(TimeSpan timeSpan)
        : this(timeSpan, typeof(RestApiTimeoutException)) { }

    public RestApiTimeoutException(TimeSpan timeSpan, string message = "")
       : this(timeSpan, typeof(RestApiTimeoutException), message) { }

    /// <summary>
    /// True when the watchdog walked away because the CALLER's token fired well before the timeout
    /// ("case 3") — on a web page, the browser leaving — rather than because the timeout elapsed.
    /// </summary>
    /// <remarks>
    /// A flag rather than a subtype on purpose: the request had already been handed to the transport,
    /// so the remote service policies must keep reading it as "transmitted, outcome unknown". The flag only
    /// tells the log writer (<c>ClientDisconnection.Demote</c>) that an aborted request explains it.
    /// </remarks>
    public bool CallerCancelled { get; init; }
}

public class RestApiSemaphoreOverflowTimeoutException(TimeSpan timeSpan, string message = "") : RestApiTimeoutException(timeSpan, typeof(RestApiSemaphoreOverflowTimeoutException), message) { }

/// <summary>
/// The caller's token was already cancelled when this call reached the transport — a spent deadline, or
/// a request whose client had already gone away: no request was built, nothing was logged, and no byte
/// left the process.
/// </summary>
/// <remarks>
/// Derives from <see cref="RestApiTimeoutException"/> for the same reason
/// <see cref="RestApiSemaphoreOverflowTimeoutException"/> does — every existing
/// <c>catch (RestApiTimeoutException)</c>, every response-handle policy and
/// <c>RestApiClient.ResolveFailureStatusCode</c>'s 408 arm keep behaving exactly as they do today. What
/// separates it is <c>the base client layer.IsNeverTransmittedFailure</c>, which recognises it.
/// <para>
/// The <see cref="TimeSpan.Zero"/> handed to the base is honest: this call spent no time waiting. The
/// base still renders "request Timeout. 0 seconds" ahead of the message, which is left alone
/// deliberately — that string is the whole family's log fingerprint and re-shaping it would re-key every
/// timeout signature in the platform. The type name leads the message, and the message names the cause
/// instead of a duration.
/// </para>
/// </remarks>
public class RestApiCancelledBeforeTransmitException(string message = "")
    : RestApiTimeoutException(TimeSpan.Zero, typeof(RestApiCancelledBeforeTransmitException), Describe(message))
{
    /// <summary>
    /// Carried by the TYPE rather than composed at each throw site, so every instance explains itself
    /// and a caller only has to name the target it refused.
    /// </summary>
    private const string Reason =
        "cancelled before transmit — the caller's token was already cancelled (deadline spent or request aborted) when this call reached the transport";

    private static string Describe(string message) =>
        string.IsNullOrWhiteSpace(message) ? Reason : $"{Reason} :: {message}";
}