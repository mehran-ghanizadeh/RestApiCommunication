using RestApiCommunication.Model.Delegates;

namespace RestApiCommunication.Interfaces;

public interface IHttpMessageInspector
{

    object BeforeSendRequest(string request);
    object BeforeSendRequest(string url, string request, string hostIp = null);
    Task<object> BeforeSendRequestAsync(string url, string request, string hostIp = null, CancellationToken cancellationToken = default);
    Task<object> BeforeSendRequestAsync(string request, CancellationToken cancellationToken = default);

    void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode);
    void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode, object correlationState);

    Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, CancellationToken cancellationToken = default);
    Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, object correlationState, CancellationToken cancellationToken = default);

    RestApiLowLevelTransmitDelegate CustomTransmitDelegate { get; set; }
    RestApiLowLevelTransmitDelegateAsync CustomTransmitDelegateAsync { get; set; }


#if DEBUG_ALSO_DUMP_RAW_OUTPUT
        /// <summary>
        /// DEBUG_ALSO_DUMP_RAW_OUTPUT only: hands the inspector the payload ALONE — the exact
        /// text that goes on the wire, before masking, before unescaping, with no send time, url, header
        /// or delimiter around it — so it can be written out a second time as a bare, replayable file.
        /// </summary>
        /// <remarks>
        /// This exists because the string the <c>BeforeSendRequest</c>/<c>AfterReceiveReply</c> pair
        /// receives is a formatted DUMP (see <c>RestApiRequestExtensions.DumpToString</c>), and no amount
        /// of parsing it back gives you the payload: the body inside it has already been masked and
        /// unescaped, and its content type survives only as a header line. Both of those are exactly what
        /// a raw capture must not lose, so the raw side-dump is fed from the source instead.
        /// <para>
        /// Declared under the constant rather than as a permanent extension point on purpose: with the
        /// toggle off the interface, its implementors and <c>RestApiClient</c> are byte-for-byte what they
        /// were, so nothing about a normal or Release build pays for a developer-local tool. The default
        /// bodies are what keep an implementor that predates the toggle compiling.
        /// </para>
        /// </remarks>
        /// <param name="body">
        /// The payload, or null when the message carries none (a GET, a 204). Empty and null are NOT the
        /// same thing to a reader of these files and neither is invented away here.
        /// </param>
        /// <param name="mediaType">
        /// The message's <c>Content-Type</c> media type, without parameters — the one thing that lets the
        /// dump name the file <c>.json</c> rather than guessing from the first character. Null when the
        /// message declared none.
        /// </param>
        void DumpRawRequestBody(string body, string mediaType) { }

        /// <inheritdoc cref="DumpRawRequestBody"/>
        void DumpRawResponseBody(string body, string mediaType) { }
#endif
}
