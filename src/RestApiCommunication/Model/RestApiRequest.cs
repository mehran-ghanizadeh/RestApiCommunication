#nullable enable

namespace RestApiCommunication.Model;

public class RestApiRequest : RestApiMessage
{
    public RestApiContentType ContentType { get; set; }
    public RestApiContentType AcceptContentType { get; set; } = RestApiContentType.Any;
    public RestApiMethod Method { get; set; } = RestApiMethod.Get;
    public string? Url { get; set; }
    public List<RestApiCookie> Cookies { get; set; } = [];
    public RestApiAuthentication? Authentication { get; set; }

    public Action<HttpRequestMessage>? OnBeforeRequest { get; set; }
    public Action<HttpResponseMessage>? OnAfterResponse { get; set; }

    /// <param name="materializedBody">
    /// The body text this method put on the wire, for the log dump to use instead of reading the
    /// content back. Null means there is nothing to hand over — a caller-supplied
    /// <see cref="RestApiMessage.CustomHttpContent"/>, or a method whose content went into the query
    /// string — and the dump reads the content as before. See <see cref="LoggableBody"/>.
    /// </param>
    internal (HttpRequestMessage request, string urlBeforeProxifying, string? materializedBody) ToInternalHttpRequestMessage(RestApiClientOptions options, RestApiMethod? method, bool includeAuthentication = true)
    {
        if (string.IsNullOrEmpty(Url))
            throw new ArgumentNullException(nameof(Url));

        var urlBeforeProxifying = Url!;
        string? materializedBody = null;
        var rq = new HttpRequestMessage()
        {
            Method = (method ?? Method).ToInternalHttpMethod(),
        };

        rq.Headers.Clear();

        rq.Headers.Accept.Clear();
        rq.Headers.Accept.Add(new(AcceptContentType.ToInternalContentType()));

        var headers = Headers.Where(q => !string.IsNullOrEmpty(q?.Name) && !string.IsNullOrEmpty(q?.Value) && !string.Equals(q?.Name, "content-type", StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var header in headers)
            rq.Headers.TryAddWithoutValidation(header.Name, header.Value);

        foreach (var cookie in Cookies)
            rq.Headers.TryAddWithoutValidation("Cookie", cookie.ToCookieHeaderValue());

        var authHeaders = includeAuthentication ? Authentication?.ToRestApiHeaderCollection() : null;
        if (authHeaders is not null)
        {
            foreach (var authHeader in authHeaders)
                rq.Headers.TryAddWithoutValidation(authHeader.Name, authHeader.Value);
        }

        if (CustomHttpContent is not null)
        {
            rq.Content = CustomHttpContent;
        }
        else
        {
            Content ??= string.Empty;
            if (rq.Method.Equals(HttpMethod.Get) ||
                rq.Method.Equals(HttpMethod.Delete) ||
                rq.Method.Equals(HttpMethod.Head))
            {
                if (!string.IsNullOrEmpty(Content))
                    urlBeforeProxifying += $"?{Content}"; //add query string only when there is one (avoids a bare trailing '?')
            }
            else
            {
                var requestContentType = ContentType.ToInternalContentType();
                var contentTypeHeader = Headers.FirstOrDefault(q => string.Equals(q?.Name, "content-type", StringComparison.OrdinalIgnoreCase));
                if (contentTypeHeader is not null) requestContentType = contentTypeHeader.Value;

                var encoding = Encoding ?? options.Encoding;
                rq.Content = encoding is null || encoding == Encoding.Default ?
                    new StringContent(Content) :
                    new StringContent(Content, encoding);

                // Hand the log the text that is actually going on the wire, so it never decodes the
                // content back to rebuild a string this method already has.
                materializedBody = LoggableBody(Content, encoding);

                // NOTE: this drops the charset StringContent set, so anything that reads the content
                // back decodes it as UTF-8 regardless of `encoding`. Left as-is deliberately — putting
                // the charset on the wire changes what every remote service receives — which is exactly why
                // LoggableBody above resolves the text here rather than leaving it to that read.
                rq.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(requestContentType);
            }
        }

        // RequestUri must normally be an absolute URI. When a proxy is configured the real (possibly relative) URL is
        // carried to the proxy via header and RequestUri is then replaced with the proxy address in ApplyProxyIfAvailable,
        // so a non-absolute URL is acceptable in that case. Without a proxy a non-absolute URL is a configuration error
        // (e.g. an empty endpoint producing a leading-slash relative path), so fail with a clear message that names the
        // offending URL instead of a bare UriFormatException.
        if (!Uri.TryCreate(urlBeforeProxifying, UriKind.Absolute, out var requestUri))
        {
            if (string.IsNullOrWhiteSpace(options.ProxyUrl))
                throw new UriFormatException($"Request URL '{urlBeforeProxifying}' is not an absolute URI and no proxy is configured.");

            requestUri = new Uri(urlBeforeProxifying, UriKind.RelativeOrAbsolute);
        }

        rq.RequestUri = requestUri;
        ApplyProxyIfAvailable(rq, options);

        return (rq, urlBeforeProxifying, materializedBody);
    }

    /// <summary>
    /// <paramref name="content"/> as it will read once <paramref name="encoding"/> has put it on the
    /// wire — which is what a capture should show, and is not always the string that was passed in.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The common case allocates nothing.</b> A UTF-8 encode followed by a UTF-8 decode is the
    /// identity on any string, so a body sent as UTF-8 (including the null and <c>Encoding.Default</c>
    /// cases, which select <c>StringContent</c>'s own UTF-8) is handed back by reference. Latin-1 and
    /// ASCII agree with UTF-8 byte for byte over U+0000..U+007F, so an all-ASCII body under either is
    /// too — settled by <see cref="Ascii.IsValid(ReadOnlySpan{char})"/>, one vectorized pass with no
    /// allocation. Airline payloads are overwhelmingly ASCII, so this is nearly all traffic.
    /// </para>
    /// <para>
    /// <b>Otherwise the string is NOT what the remote service receives, and the round trip is the point.</b>
    /// 19 remote service clients send <c>iso-8859-1</c>. A character it can represent — <c>é</c> as the lone
    /// byte 0xE9 — is not valid UTF-8, and one it cannot — any Persian or CJK letter — is replaced by
    /// <c>?</c> by the encoder before it ever leaves. Re-decoding what was encoded reproduces both
    /// faithfully: <c>é</c> stays <c>é</c>, and the <c>?</c> the remote service will actually get is shown as
    /// <c>?</c> rather than as the original text, which would be the capture claiming something untrue.
    /// </para>
    /// <para>
    /// This replaced returning null here and letting the log read the content back instead. That read
    /// decoded the bytes as UTF-8 no matter what encoded them — the charset is stripped from the
    /// content type above — so every non-ASCII character in a Latin-1 request body was written to the
    /// capture as U+FFFD. The round trip below is also strictly cheaper than that read, which cost an
    /// extra <c>ReadAsByteArrayAsync</c> copy on top of the same decode.
    /// </para>
    /// </remarks>
    internal static string LoggableBody(string content, Encoding? encoding)
    {
        const int Latin1CodePage = 28591;
        const int AsciiCodePage = 20127;

        if (encoding is null || encoding.CodePage == Encoding.UTF8.CodePage)
            return content;

        if (encoding.CodePage is Latin1CodePage or AsciiCodePage && Ascii.IsValid(content))
            return content;

        return encoding.GetString(encoding.GetBytes(content));
    }

    internal async Task<(HttpRequestMessage request, string urlBeforeProxifying, string? materializedBody)> ToInternalHttpRequestMessageAsync(RestApiClientOptions options, RestApiMethod? method, CancellationToken cancellationToken)
    {
        var result = ToInternalHttpRequestMessage(options, method, includeAuthentication: false);
        if (Authentication is null)
            return result;

        var headers = await Authentication.ToRestApiHeaderCollectionAsync(cancellationToken);
        if (headers is not null)
            foreach (var header in headers)
                result.request.Headers.TryAddWithoutValidation(header.Name, header.Value);

        return result;
    }

    private static void ApplyProxyIfAvailable(HttpRequestMessage request, RestApiClientOptions clientOptions)
    {
        const int chunkSize = 200;
        if (string.IsNullOrWhiteSpace(clientOptions.ProxyUrl))
            return;

        var headerData = request.RequestUri is not null ?
            request.RequestUri.ToString().EncodeUrl() :
            string.Empty;

        if (headerData.Length <= chunkSize)
        {
            request.Headers.TryAddWithoutValidation(ProxyHeaderPrefix, headerData);
        }
        else
        {
            var segments = ProxySegments(headerData, chunkSize);
            for (var i = 0; i < segments.Count; i++)
                request.Headers.TryAddWithoutValidation($"{ProxyHeaderPrefix}-segments-{i}", segments[i]);
        }

        request.RequestUri = new Uri(clientOptions.ProxyUrl);
    }

    /// <summary>
    /// <paramref name="headerData"/> split into ordered chunks of at most <paramref name="chunkSize"/>,
    /// one per <c>{prefix}-segments-N</c> header.
    /// </summary>
    /// <remarks>
    /// A <c>for</c> over the offset, replacing <c>while (seek * chunkSize &lt;= headerData.Length)</c>.
    /// That condition ran one extra iteration whenever the length was an EXACT multiple of the chunk
    /// size, and <c>Math.Min</c> then produced a zero-length substring — so a final segment header went
    /// out with an empty value at 400, 600, 800 characters and so on. Not a rare shape: the value is
    /// base64, whose length is always a multiple of 4, as is the chunk size. Extracted rather than
    /// fixed in place because it is the arithmetic that was wrong, and <c>RestApiClientOptions</c>
    /// cannot be constructed without a whole transmit-options graph, so the caller has no test seam.
    /// </remarks>
    internal static List<string> ProxySegments(string headerData, int chunkSize)
    {
        var segments = new List<string>();

        for (var offset = 0; offset < headerData.Length; offset += chunkSize)
            segments.Add(headerData.Substring(offset, Math.Min(chunkSize, headerData.Length - offset)));

        return segments;
    }
}
