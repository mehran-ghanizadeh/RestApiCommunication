using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Unicode;

namespace RestApiCommunication.Extensions;
public static partial class RestApiHttpMessageExtensions
{
    // Credential-bearing values (Authorization, X-Api-Key, Set-Cookie, …) must never reach the
    // outbound remote service log in clear text.
    //
    // Read from SensitiveBodyMasker rather than spelled here: the uniform width is a SECURITY property
    // (three widths used to leak the length of what was hidden) and it only holds while every writer
    // reads the same constant. These headers are the ones the synthesized cURL is assembled FROM, so a
    // fourth spelling here would put a different width beside the body's in the same file.
    private const string MaskedHeaderValue = SensitiveBodyMasker.MaskToken;

    internal static Encoding GetEncoding(this HttpContent content)
    {
        var charset = content.Headers.ContentType?.CharSet;
        if (string.IsNullOrWhiteSpace(charset))
            return Encoding.UTF8;

        try
        {
            return Encoding.GetEncoding(charset.Trim().Trim('"'));
        }
        catch
        {
            // Bogus charset name, or a legacy code page that isn't registered on this
            // target (net10 only ships UTF-*/ASCII/Latin1 unless CodePagesEncodingProvider
            // is registered). UTF-8 is the safe default for modern API payloads.
            return Encoding.UTF8;
        }
    }

    internal static string GetContentAsString(this HttpContent content, Encoding forcedEncoding = null)
        => GetContentAsStringAsync(content, forcedEncoding).RunSync();

    internal static async Task<string> GetContentAsStringAsync(this HttpContent content, Encoding forcedEncoding = null)
    {
        if (content is null)
            return null;

        var contentBytes = await content.ReadAsByteArrayAsync();

        // Ordinal, not q.ToLower(): the old form allocated a lowercased string per header value on
        // every response, and — worse — ToLower() is culture-sensitive, so under tr-TR "GZIP" maps to
        // "gzıp" (dotless i), this test answered false, and the body was handed to the decoder still
        // compressed. That is a mojibake bug that only reproduces on a Turkish-culture host.
        if (content.Headers.ContentEncoding.Contains("gzip", StringComparer.OrdinalIgnoreCase))
        {
            using var memoryStream = new MemoryStream(contentBytes, writable: false);
            using var decompressedStream = new GZipStream(memoryStream, CompressionMode.Decompress);

            // Pre-sized from the gzip trailer and read back via GetBuffer, so a decompressed remote service body
            // costs ONE array instead of a doubling staircase plus a full ToArray() copy. Every one of those
            // is a Large Object Heap allocation past 85,000 bytes, on a heap that is not compacted — and this
            // runs on every gzip response from every remote service, fanned out in parallel.
            using var decompressed = new MemoryStream(EstimateDecompressedCapacity(contentBytes));
            await decompressedStream.CopyToAsync(decompressed);

            return content.DecodeBody(decompressed.GetBuffer(), (int)decompressed.Length, forcedEncoding);
        }

        return content.DecodeBody(contentBytes, forcedEncoding);
    }

    /// <remarks>
    /// The last four bytes of a gzip member are ISIZE — the uncompressed size modulo 2^32 — so the final
    /// buffer size is knowable before the first byte is inflated. It is a HINT, never a bound: a concatenated
    /// multi-member body reports only its last member and a corrupt trailer can report anything, so the value
    /// is clamped to a plausible ratio of the compressed length and to a hard ceiling. A short guess only
    /// costs the growth it was meant to save.
    /// </remarks>
    private static int EstimateDecompressedCapacity(byte[] gzip)
    {
        const int minCapacity = 4 * 1024;
        const int maxCapacity = 64 * 1024 * 1024;

        // 18 bytes is the smallest possible gzip member (10-byte header + 8-byte trailer).
        if (gzip.Length < 18)
            return minCapacity;

        var isize = BinaryPrimitives.ReadUInt32LittleEndian(gzip.AsSpan(gzip.Length - 4));
        var plausible = Math.Max(minCapacity, Math.Min((long)gzip.Length * 20, maxCapacity));

        return (int)Math.Clamp(isize, minCapacity, plausible);
    }

    private static string DecodeBody(this HttpContent content, byte[] bytes, Encoding forcedEncoding = null)
        => content.DecodeBody(bytes, bytes.Length, forcedEncoding);

    /// <param name="count">
    /// How much of <paramref name="bytes"/> is payload. The buffer is over-long whenever it came from
    /// <c>MemoryStream.GetBuffer()</c>, so decoding <c>bytes.Length</c> would append the stream's unwritten
    /// tail as NUL characters.
    /// </param>
    private static string DecodeBody(this HttpContent content, byte[] bytes, int count, Encoding forcedEncoding = null)
    {
        // An explicit override wins outright. It is set only for an endpoint that returns a legacy
        // code page without declaring it, where BOTH rules below are wrong: there is no declared
        // charset to trust, and the UTF-8 fallback produces mojibake.
        if (forcedEncoding is not null)
            return forcedEncoding.GetString(bytes, 0, count);

        var declared = content.GetEncoding();

        // A remote service's fronting server often stamps a non-UTF-8 charset on its error
        // responses (500 pages, default-locale code pages) while the body bytes are
        // actually UTF-8 — decoding those UTF-8 bytes as a single-byte code page produces
        // mojibake (e.g. Persian "خطای داخلی سرور" logged as "Ų®Ų·Ų§Ū ..."). When the
        // bytes are valid UTF-8, trust the bytes over the declared single-byte charset.
        // Real Latin1/code-page text contains lone high bytes that fail UTF-8 validation,
        // so this never mis-flips a genuinely legacy-encoded body to UTF-8.
        if (declared.CodePage != Encoding.UTF8.CodePage && IsValidUtf8(bytes.AsSpan(0, count)))
            return Encoding.UTF8.GetString(bytes, 0, count);

        return declared.GetString(bytes, 0, count);
    }

    /// <remarks>
    /// This used to decode the whole body with a throw-on-invalid <c>UTF8Encoding</c> and catch
    /// <see cref="DecoderFallbackException"/> — building, and immediately discarding, a full UTF-16
    /// copy of a payload that can be several megabytes, and using an exception to report the ordinary
    /// negative answer. <see cref="Utf8.IsValid"/> answers the same question with a vectorized scan,
    /// no allocation and no throw.
    /// </remarks>
    private static bool IsValidUtf8(ReadOnlySpan<byte> bytes) => Utf8.IsValid(bytes);

    /// <summary>
    /// The separator between a header's name and its value in a written capture.
    /// </summary>
    /// <remarks>
    /// <c>"Name: Value"</c>, the HTTP wire spelling — not the column alignment
    /// <c>FormatTextColumns</c> used to produce. The alignment was width-of-the-widest-name dependent,
    /// so the same header was written at a different offset in every capture, and every reader had to
    /// re-derive the split from a run of spaces rather than a delimiter. It also made the section
    /// quadratic to widen and forced two writers in this solution to disagree:
    /// <c>PublicApiLoggingMiddleware.FormatHeaders</c> has always written this form.
    /// <para>
    /// Captures written before this change still exist on disk and are still read: every reader
    /// accepts BOTH shapes. See <c>LogHtmlRenderer.ReadHeaderPairs</c>/<c>AppendHeaderLine</c>
    /// and <c>Common.RegexParsers.LogRegexParser</c>.
    /// </para>
    /// </remarks>
    internal const string HeaderSeparator = ": ";

    /// <summary>
    /// Appends one <c>Name: Value</c> line per header VALUE — a header with several values gets one
    /// line each, which is what the column writer did too.
    /// </summary>
    /// <remarks>
    /// A plain loop rather than the <c>Empty().Concat().Concat().Aggregate()</c> chain this replaces:
    /// that shape allocated a tuple sequence, three iterators and a <c>string[2]</c> per header, then
    /// handed the list to <c>FormatTextColumns</c>, which materialized it AGAIN to measure the column
    /// widths. It ran on every outbound request and every response.
    /// </remarks>
    private static void AppendHeaderLines(StringBuilder sb, HttpHeaders headers, bool skipProxyHeaders)
    {
        foreach (var (name, values) in headers)
        {
            // Proxy headers carry the target URL; hidden from logs.
            if (skipProxyHeaders && IsProxyHeader(name))
                continue;

            // Judged once per header, not once per value.
            var masked = SensitiveHttpKeyMasker.IsSensitiveKey(name);

            foreach (var value in values)
                sb.Append(name).Append(HeaderSeparator).Append(masked ? MaskedHeaderValue : value).Append(br);
        }
    }

    public static string GetMessageHttpHeaders(this HttpRequestMessage message)
    {
        try
        {
            var sb = new StringBuilder(256);

            AppendHeaderLines(sb, message.Headers, skipProxyHeaders: true);

            // message.Content is null for a body-less request (e.g. GET).
            if (message.Content is not null)
                AppendHeaderLines(sb, message.Content.Headers, skipProxyHeaders: true);

            return sb.ToString();
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static string GetMessageHttpHeaders(this HttpResponseMessage message)
    {
        try
        {
            var sb = new StringBuilder(256);

            // The status line, then a blank line, then the headers — the shape the renderer's
            // StatusLinePattern and the mock parser's Response regex both anchor on. Unchanged.
            sb.Append(message.StatusCodeLine()).Append(br2);

            // Not filtered for proxy headers: a remote service's RESPONSE never carries them, and the column
            // writer this replaces did not filter here either.
            AppendHeaderLines(sb, message.Headers, skipProxyHeaders: false);

            if (message.Content is not null)
                AppendHeaderLines(sb, message.Content.Headers, skipProxyHeaders: false);

            return sb.ToString();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <remarks>
    /// Two details, both of which the readers had to be made tolerant of before this was worth fixing:
    /// <c>ToUpperInvariant</c> rather than <c>ToUpper</c>, because a scheme is a wire token and must not
    /// vary with the host's culture; and the reason phrase is omitted rather than interpolated when it
    /// is absent. <see cref="HttpResponseMessage.ReasonPhrase"/> is null for any status code .NET has no
    /// description for — a remote service answering 599 — which used to write <c>"HTTPS/1.1 599 "</c> with a
    /// dangling separator and nothing after it.
    /// </remarks>
    public static string StatusCodeLine(this HttpResponseMessage message)
    {
        var line = $"{message.RequestMessage.RequestUri.Scheme.ToUpperInvariant()}/{message.Version} {(int)message.StatusCode}";

        return string.IsNullOrEmpty(message.ReasonPhrase) ? line : $"{line} {message.ReasonPhrase}";
    }

    internal static void AddCookies(this CookieContainer cookieContainer, Uri uri, IEnumerable<string> cookiesHeader)
    {
        foreach (string item in cookiesHeader)
        {
            try { cookieContainer.SetCookies(uri, item); }
            catch (CookieException) { }
        }
    }

    public static RestApiRequest AddHeader(this RestApiRequest request, string name, string[] values)
    {
        foreach (var value in values)
            request.AddHeader(name, value);

        return request;
    }

    public static RestApiRequest AddHeader(this RestApiRequest request, string name, string value)
    {
        request.Headers.Add(new(name, value));
        return request;
    }

    public static RestApiRequest AddHeader<T>(this RestApiRequest request, string name, T value) where T : struct
    {
        request.Headers.Add(new(name, value.ToString()));
        return request;
    }

    public static RestApiRequest AddOrUpdateHeader(this RestApiRequest request, string name, string value)
    {
        CheckAndThrowsForInvalidHost(name, value);
        if (!request.Headers.Any(q => q.Name == name))
            request.Headers.Add(new(name, value));
        else
            request.Headers.FirstOrDefault(q => q.Name == name).Value = value;

        return request;
    }

    /// <remarks>
    /// <c>value.ToString()</c>, not <c>value</c>. Handing the struct straight back bound to THIS method
    /// again — the <c>string</c> overload cannot take a <c>T : struct</c>, so overload resolution picked
    /// the generic one — giving unbounded recursion and a <see cref="StackOverflowException"/>, which
    /// .NET does not let a process catch: the host dies. Latent only because nothing calls it yet;
    /// <see cref="AddHeader{T}(RestApiRequest, string, T)"/> beside it has always converted correctly.
    /// </remarks>
    public static RestApiRequest AddOrUpdateHeader<T>(this RestApiRequest request, string name, T value) where T : struct
        => request.AddOrUpdateHeader(name, value.ToString());

    public static RestApiRequest AddHeaders(this RestApiRequest request, ICollection<KeyValuePair<string, string>> headers)
    {
        CheckAndThrowsDuplicateKeys(headers);
        foreach (var header in headers)
            request.AddHeader(header.Key, header.Value);

        return request;
    }

    public static RestApiRequest AddOrUpdateHeaders(this RestApiRequest request, ICollection<KeyValuePair<string, string>> headers)
    {
        CheckAndThrowsDuplicateKeys(headers);
        foreach (var pair in headers)
            request.AddOrUpdateHeader(pair.Key, pair.Value);

        return request;
    }

    private static void CheckAndThrowsDuplicateKeys(ICollection<KeyValuePair<string, string>> headers)
    {
        var duplicateKeys = headers
            .GroupBy(pair => pair.Key.ToUpperInvariant())
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToList();

        if (duplicateKeys.Count > 0)
        {
            throw new ArgumentException($"Duplicate header names exist: {string.Join(", ", duplicateKeys)}");
        }
    }

    private static readonly Regex PortSplitRegex = PartSplit();

    private static void CheckAndThrowsForInvalidHost(string name, string value)
    {
        static bool InvalidHost(string host) => Uri.CheckHostName(PortSplitRegex.Split(host)[0]) == UriHostNameType.Unknown;

        if (name == "Host" && InvalidHost(value))
            throw new ArgumentException("The specified value is not a valid Host header string.", nameof(value));

        return;

    }


[GeneratedRegex(@":\d+")]
private static partial Regex PartSplit();
}