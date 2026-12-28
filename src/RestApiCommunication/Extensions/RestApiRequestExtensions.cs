using RestApiCommunication.Utilities;

namespace RestApiCommunication.Extensions;

internal static class RestApiRequestExtensions
{
    /// <param name="materializedBody">
    /// The body text <c>ToInternalHttpRequestMessage</c> put on the wire, when it could prove that
    /// reading the content back would produce the same string. Reading it back costs an encode, a
    /// second byte[] and a fresh UTF-16 string — roughly 4x the body, on the LOH for a SOAP envelope —
    /// to rebuild a string that is still in scope at the call site. Null means no shortcut was
    /// available (custom content, a non-round-tripping encoding, or a query-string method), and the
    /// read below runs exactly as it did before.
    /// </param>
    public static string DumpToString(this HttpRequestMessage rq, RestApiClientOptions options, string requestUrl, HttpClient client, string materializedBody)
    {
        // The ?? is not a null-body guard: an empty body is a real value that reaches BuildLog as "".
        // Only a null — "no shortcut" — falls through to the read.
        var rawContent = materializedBody ?? rq.Content?.GetContentAsString();
        return BuildLog(rq, options, requestUrl, client, rawContent);
    }

    /// <inheritdoc cref="DumpToString"/>
    public static async Task<string> DumpToStringAsync(this HttpRequestMessage rq, RestApiClientOptions options, string requestUrl, HttpClient client, string materializedBody)
    {
        // Same content as the sync overload, but read without RunSync — used from the async log path
        // (RestApiClient.OnBeforeRequestAsync) so we don't block a threadpool thread per outbound call.
        // When materializedBody is offered there is nothing to read and nothing to block on either.
        var rawContent = materializedBody
            ?? (rq.Content is null ? null : await rq.Content.GetContentAsStringAsync());

        return BuildLog(rq, options, requestUrl, client, rawContent);
    }

    private static string BuildLog(HttpRequestMessage rq, RestApiClientOptions options, string requestUrl, HttpClient client, string rawContent)
    {
        var headers = string.Empty;
        var content = string.Empty;

        try
        {
            headers = rq.GetMessageHttpHeaders();

            // Masking runs AFTER Regex.Unescape deliberately: an escaped \"password\" must be masked
            // in the form the log will actually show, not the form it arrived in.
            content = RestApiLogMasking.MaskIfEnabled(
                options.UnescapeCharactersInLog ? Regex.Unescape(rawContent ?? string.Empty) : rawContent,
                options.SkipBodyMasking);
        }
        catch (Exception)
        {
            content = RestApiLogMasking.MaskIfEnabled(rawContent, options.SkipBodyMasking);
        }

        // The URL is masked too, not just the body: a remote service that takes its credentials in the query
        // string (some authentication endpoints take …/authenticate?username=…&password=…) would otherwise
        // still write them in clear, and the synthesized cURL would copy them into a replayable command.
        // SensitiveBodyMasker's form/query rule already handles the ?key=value shape.
        var loggedUrl = RestApiLogMasking.MaskIfEnabled(
            string.IsNullOrWhiteSpace(options.ProxyUrl) ? rq.RequestUri?.ToString() ?? requestUrl : $"~ {requestUrl}",
            options.SkipBodyMasking);

        const string start = "⸨";
        const string end = "⸩";

        // The cURL repro is no longer written here. It duplicated every header and the whole body that
        // the Headers: and Body: sections above already carry, roughly doubling each POST capture —
        // costly enough that three remote services opted out and lost the repro entirely. LogHtmlRenderer
        // now synthesizes it from those sections plus this line, which carries only the facts the file
        // cannot otherwise supply.
        var transmit = BuildTransmitFacts(options, client).ToLogLine();
        var transmitSection = transmit is null
            ? string.Empty
            : $"{CurlTransmitFacts.SectionLabel}{br}================{br}{transmit}{br2}";

        // The body's own delimiters, split so the payload itself can be handed to the flat concat below
        // as ONE part rather than being interpolated into a section string first. Both are empty when
        // there is no body, which drops the whole section exactly as the conditional it replaces did —
        // `content` is null-or-empty in that case and contributes nothing.
        var hasBody = !string.IsNullOrEmpty(content);
        var bodyOpening = hasBody ? $"Body:{br}================{br}{start}{br}" : string.Empty;
        var bodyClosing = hasBody ? $"{br}{end}{br2}" : string.Empty;

        // One FLAT concat. The point is the TERNARY this replaces, not the `+` chain: a `+` chain of
        // interpolated strings is already folded by the compiler into a single string.Concat (the
        // response dump beside this one relies on exactly that), but it cannot fold ACROSS a ternary —
        // so the conditional body section was materialized as a string of its own and the outer chain
        // then built the final one from it. Two full-size copies of the payload per capture, both on
        // the LOH once a request body passes ~42K chars, which SOAP search envelopes do.
        // Measured: 4N+1,880 bytes before, 2N+928 after, for an N-char body — one copy saved, flat 2x.
        //
        // Keep it flat and keep every part string-typed: re-introducing a ternary section restores the
        // intermediate copy, and a non-string hole makes the compiler build the whole thing through
        // DefaultInterpolatedStringHandler, whose buffer grows by doubling instead. rq.Method is spelled
        // .ToString() for that reason — the handler called it implicitly before.
        //
        // The emitted text is byte-for-byte what the `+` chain produced — LogHtmlRenderer and
        // Common.RegexParsers.LogRegexParser both anchor on this layout, %%Action%% and
        // %%DateTime%% included.
        return string.Concat(
            "============================================================================================ Action: [%%Action%%] ======================", br2, br,
            "##################### Request #####################", br2,
            "Request Time:", br, "================", br,
            "%%DateTime%%", br2,
            "Url:", br, "================", br,
            "[", rq.Method.ToString(), "]  ", loggedUrl, br2,
            "MachineName:", br, "================", br,
            Environment.MachineName.ToUpper(), br2,
            "Headers:", br, "================", br,
            headers, br2,
            bodyOpening, content, bodyClosing,
            transmitSection);
    }

    /// <summary>
    /// A deadline as whole seconds for the <c>Transmit:</c> line, or null when there is nothing worth
    /// writing.
    /// </summary>
    /// <remarks>
    /// The floor is one SECOND, not zero. The cast truncates, so a sub-second deadline built with
    /// <c>TimeSpan.FromMilliseconds</c> — which remote services do build — would write <c>timeout=0</c> and
    /// synthesize <c>--max-time 0</c>, a cURL that fails instantly. Omitting the fact is strictly
    /// better than emitting a wrong one. The same bound also covers
    /// <see cref="System.Threading.Timeout.InfiniteTimeSpan"/>, which is negative and so can never
    /// satisfy it; the clause that used to test for it separately was dead.
    /// <para>
    /// Split out from <see cref="BuildTransmitFacts"/> so the rule has a name and a seam:
    /// <c>RestApiClientOptions</c> cannot be constructed without a whole transmit-options graph, which
    /// is why none of these boundaries had a test.
    /// </para>
    /// </remarks>
    internal static int? TransmitTimeoutSeconds(TimeSpan? deadline) =>
        deadline is { TotalSeconds: >= 1 } d ? (int)d.TotalSeconds : null;

    /// <summary>
    /// The facts a cURL repro needs that the log's own sections cannot supply — they live on the
    /// <see cref="HttpClient"/> and the options, not on the request message.
    /// </summary>
    private static CurlTransmitFacts BuildTransmitFacts(RestApiClientOptions options, HttpClient client)
    {
        // The deadline comes from the OPTIONS, never from client.Timeout: RestApiHttpClientFactory sets
        // every pooled client to Timeout.InfiniteTimeSpan on purpose, because
        // RestApiClientHelper.SendWithTimeoutAndCancellationAsync owns the per-request deadline
        // (transmit > client options > 180s fallback). Reading client.Timeout put "timeout=0" on every
        // capture and "--max-time 0" into every synthesized cURL. Nothing is emitted when no explicit
        // timeout was set — the 180s fallback is a constant, not a fact worth a line.
        var proxy = client is not null && client.DefaultRequestHeaders.Contains("Proxy-Authorization");

        return new CurlTransmitFacts(
            timeoutSeconds: TransmitTimeoutSeconds(options.TimeOut),
            tls: options.SslProtocols,
            insecure: options.IgnoreSslCertificateValidation,
            proxy: proxy,
            graphQl: options.Serializer == RestApiSerializerType.GraphQL);
    }
}