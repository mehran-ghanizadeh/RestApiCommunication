using System.Net;
namespace RestApiCommunication.Exceptions;

/// <summary>
/// Thrown when the transport itself succeeded but the response was judged unacceptable.
/// </summary>
/// <remarks>
/// <b>The message carries the diagnosis, not just the type name.</b> This exception used to render as
/// the bare string <c>"RestApiTransmitFailedException::"</c>: the status code and the response body
/// were captured as properties and then shown nowhere a reader looks. 754 ticketing and order
/// failures a day across four flight call sites were logged with nothing in them but that type name,
/// which left "one remote service is down" and "many remote services failing occasionally" indistinguishable in
/// the logs — and those two need opposite responses.
/// <para>
/// <b>No inner exception, deliberately.</b> <c>LogService.HttpStatusCodeOf</c> reads
/// <see cref="StatusCode"/> off <c>GetBaseException()</c>, and that works only because this type is
/// the innermost frame whenever it is in the chain at all. Giving it an inner exception would stop
/// the <c>HttpStatusCode</c> property reaching the log, silently.
/// </para>
/// </remarks>
public partial class RestApiTransmitFailedException : RestApiException
{
    /// <summary>
    /// How much of the response body reaches the message. A remote service error body is normally a short
    /// fault or JSON envelope; the cap exists for the ones that answer a failed booking with a
    /// multi-megabyte HTML page, which must not be copied into every structured log event and error-log row.
    /// </summary>
    private const int ContentSnippetMaxLength = 512;

    public RestApiTransmitFailedException(HttpStatusCode statusCode)
        : this(statusCode, content: null, target: null) { }

    public RestApiTransmitFailedException(HttpStatusCode statusCode, string content)
        : this(statusCode, content, target: null) { }

    public RestApiTransmitFailedException(HttpStatusCode statusCode, string content, string target)
        : base(Describe(statusCode, content, target))
    {
        StatusCode = statusCode;
        Content = content;
        Target = target;
    }

    public HttpStatusCode StatusCode { get; private set; }

    /// <summary>The response body in full. The message carries only a capped snippet of it.</summary>
    public string Content { get; private set; }

    /// <summary>
    /// Scheme, host and path of the upstream that answered, without its query string — null when the
    /// throwing policy had no request to name.
    /// </summary>
    public string Target { get; private set; }

    private static string Describe(HttpStatusCode statusCode, string content, string target)
    {
        var message = new StringBuilder($"{typeof(RestApiTransmitFailedException).Name}:: HTTP {(int)statusCode} {statusCode}");

        if (!string.IsNullOrWhiteSpace(target))
            message.Append($" :: {target}");

        var snippet = Snippet(content);
        if (snippet is not null)
            message.Append($" :: {snippet}");

        return message.ToString();
    }

    /// <summary>
    /// The loggable form of a response body: masked, collapsed to one line, and capped.
    /// </summary>
    /// <remarks>
    /// Masked for the same reason the transmit log dump is — the body of a failed auth or payment call
    /// is exactly where a token or a card number sits, and unlike that dump this string is retained for
    /// the whole log retention window rather than sitting in one remote service log file.
    /// <para>
    /// Collapsed to one line because an exception message is read as a single line in a structured log's event list
    /// and in an error-log grid; a raw SOAP fault's newlines turn one event into an unreadable block there.
    /// </para>
    /// </remarks>
    private static string Snippet(string content)
    {
        var masked = RestApiLogMasking.MaskIfEnabled(content);
        if (string.IsNullOrWhiteSpace(masked))
            return null;

        var collapsed = WhitespaceRunRegex().Replace(masked, " ").Trim();

        return collapsed.Length > ContentSnippetMaxLength
            ? string.Concat(collapsed.AsSpan(0, ContentSnippetMaxLength), "… (truncated)")
            : collapsed;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRunRegex();
}
