namespace RestApiCommunication.Extensions;

#nullable enable

/// <summary>
/// Renders the target of an outbound call as a short, log-safe string.
/// </summary>
/// <remarks>
/// Every exception this library throws on a failed call used to name only itself — a
/// <c>SocketException</c> re-wrapped as a bare <c>RestApiException</c>, or a
/// <c>RestApiTimeoutException</c> reporting nothing but a duration — so 458 connection failures and
/// 882 timeouts a day across 15 flight and hotel call sites could not be attributed to an upstream at
/// all. Whoever read those events could conclude only "something upstream is down". The target is the
/// missing half of every one of them.
/// <para>
/// <b>The query string is deliberately dropped.</b> Remote service URLs carry credentials, session tokens
/// and passenger identifiers in the query, and this string lands in an exception message that a log
/// keeps for its whole retention window. Scheme, host and path identify the upstream, which is the
/// entire diagnostic need; the query would add only the part that must not be retained.
/// </para>
/// </remarks>
public static class RestApiTargetExtensions
{
    private const string UnknownTarget = "<unknown target>";

    /// <summary>Method plus scheme, host and path of a request — never its query string.</summary>
    public static string DescribeTarget(this HttpRequestMessage? request) =>
        request is null ? UnknownTarget : $"{request.Method} {request.RequestUri.DescribeTarget()}";

    /// <summary>Scheme, host and path of a URI — never its query string or fragment.</summary>
    public static string DescribeTarget(this Uri? uri)
    {
        if (uri is null)
            return UnknownTarget;

        // GetLeftPart(Path) is the framework's own "everything up to but excluding the query" split,
        // so a path holding an encoded '?' is not truncated early the way a manual IndexOf would
        // truncate it. It requires an absolute URI, hence the relative fallback below.
        if (uri.IsAbsoluteUri)
            return uri.GetLeftPart(UriPartial.Path);

        var original = uri.OriginalString;
        if (string.IsNullOrEmpty(original))
            return UnknownTarget;

        var queryStart = original.IndexOfAny(['?', '#']);
        return queryStart < 0 ? original : original[..queryStart];
    }
}
