using System.Security.Cryptography;
using RestApiCommunication.Model.ResponseHandlePolicies.Redirect;
using RestApiCommunication.Model.ResponseHandlePolicies.UnauthorizedAccess;
using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Extensions;

#nullable enable

internal static class RestApiResponseExtensions
{
    internal static bool Failed(this HttpStatusCode httpStatusCode) =>
        httpStatusCode != HttpStatusCode.OK &&
        httpStatusCode != HttpStatusCode.Created &&
        httpStatusCode != HttpStatusCode.Accepted;

    internal static RestApiResponse ApplyResponseHandlePolicy(this RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiTransmitOptions? restApiTransmitOptions, Func<RestApiTransmitOptions?, RestApiResponse> execute)
    {
        var policyList = restApiTransmitOptions?.ResponseHandlePolicyList;
        if (policyList is not null && policyList.Count > 0)
        {
            foreach (var policy in policyList)
                restApiResponse = policy.HandleCondition(restApiResponse, restApiRequest, restApiTransmitOptions, execute);
        }

        return restApiResponse;
    }

    // Takes the response itself rather than a Task: the body is now decoded by the caller before this
    // runs, so there is no longer an in-flight read to await here.
    internal static async Task<RestApiResponse> ApplyResponseHandlePolicyAsync(this RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiTransmitAsyncOptions? restApiTransmitOptions, Func<RestApiTransmitAsyncOptions?, Task<RestApiResponse>> execute)
    {
        var policyList = restApiTransmitOptions?.ResponseHandlePolicyList;
        if (policyList is not null && policyList.Count > 0)
        {
            foreach (var policy in policyList)
                restApiResponse = await policy.HandleConditionAsync(restApiResponse, restApiRequest, restApiTransmitOptions, execute);
        }

        return restApiResponse;
    }

    private const string SuccessBodyOmittedPlaceholder = "<response body omitted on success (LogResponseBodyOnlyOnFailure)>";
    private const string BodyNotReadPlaceholder = "<response body not read (CompletionOption = ResponseHeadersRead)>";

    /// <param name="materializedBody">
    /// The body <c>RestApiClient</c> already decoded for this response. Never re-read
    /// <see cref="HttpResponseMessage.Content"/> here — that was a second full byte[] + string copy of
    /// the payload on every single call, on top of the copy the typed response keeps.
    /// </param>
    /// <param name="bodyNotRead">
    /// True when the caller deliberately skipped the body (<c>ResponseHeadersRead</c>), so the log says
    /// so instead of showing an empty body.
    /// </param>
    public static string DumpToString(this HttpResponseMessage rs, RestApiClientOptions options, string? materializedBody, bool bodyNotRead)
    {
        var headers = string.Empty;

        // When enabled, a successful (2xx) response logs only its status line + headers, not the body.
        // The status code stays in `headers` via StatusCodeLine(); non-success bodies are still logged in full,
        // and exceptions are logged separately by the caller's catch block.
        var omitBody = options.LogResponseBodyOnlyOnFailure && !rs.StatusCode.Failed();

        // Decided BEFORE the body is touched, not after. Both cases replace the body outright, so any
        // work done on it below produces a value that is then thrown away — and when the payload
        // carries escapes the unescape below is a full UTF-16 copy of it, on the large-object heap past
        // ~42K chars. That cost fell on every omitted capture, because UnescapeCharactersInLog defaults
        // to true. (A body with no backslash at all is already free: Regex.Unescape hands the same
        // instance back, measured, so this gate takes nothing away from the XML/SOAP remote services and
        // pays for itself on the JSON ones, whose escaped quotes are exactly what it copies.)
        // Non-null here means "the body does not reach the capture".
        var bodyPlaceholder =
            bodyNotRead ? BodyNotReadPlaceholder :
            omitBody ? SuccessBodyOmittedPlaceholder :
            null;

        // Only the two calls that can throw are guarded, and the fallback is simply "keep what we had".
        // Restating the placeholder ternary inside the catch to vary one argument meant two copies of
        // the "not read / omitted / masked" policy, either of which could be edited alone.
        var loggableBody = materializedBody;
        try
        {
            headers = rs.GetMessageHttpHeaders();

            // Regex.Unescape throws on a malformed trailing escape.
            if (bodyPlaceholder is null && options.UnescapeCharactersInLog)
                loggableBody = Regex.Unescape(materializedBody ?? string.Empty);
        }
        catch (Exception)
        {
            // Nothing to undo: the only assignment above is the one that threw, so loggableBody still
            // holds materializedBody and headers holds whatever was read. This runs inside
            // ExecuteAsync's try, which rethrows, so letting either escape would fail the remote service
            // call over a log line.
        }

        // The response is masked as well as the request, and that is the point rather than an extra:
        // the request carries a username and password, but it is the RESPONSE that hands back the
        // reusable session token.
        var content = bodyPlaceholder ?? RestApiLogMasking.MaskIfEnabled(loggableBody, options.SkipBodyMasking);

        const string start = "⟦";
        const string end = "⟧";
        const string finished = "🔚";

        // Every hole here is string-typed and the whole expression is one unbroken `+` chain, so the
        // compiler folds it into a SINGLE string.Concat — the body is copied into the capture exactly
        // once. Measured, not assumed: 2N+472 bytes for an N-char body, identical to a hand-written
        // flat Concat. Do not wrap a section in a ternary to make it conditional; that is what costs a
        // second full-size copy, and it is what the request dump beside this one had to be unpicked
        // from (see RestApiRequestExtensions.BuildLog).
        var log =
            $"##################### Response #####################{br2}" +
            $"Reply Time:{br}================{br}" +
            $"%%DateTime%%{br2}" +
            $"Headers:{br}================{br}" +
            $"{headers}{br2}" +
            $"Body:{br}================{br}" +
            $"{start}{br}{content}{br}{end}{br2}{finished}";

        return log;
    }
}
