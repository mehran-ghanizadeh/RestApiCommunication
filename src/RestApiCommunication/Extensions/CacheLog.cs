using System;

namespace RestApiCommunication.Extensions;

/// <summary>
/// Builds a call-log capture for a <b>cache read</b> — a lookup answered out of Redis instead of
/// travelling to the vendor — in the same grammar <see cref="RestApiRequestExtensions"/> and
/// <see cref="RestApiResponseExtensions"/> write for a real call, so <c>LogHtmlRenderer</c>
/// renders it as the transaction it stands in for.
/// </summary>
/// <remarks>
/// <para>
/// These reads were previously logged through <c>CustomMessageInspector</c>'s
/// <c>BeforeSendRequest(url, request)</c> / <c>AfterReceiveReply(reply, status, correlationState)</c>
/// overloads, which emit the LEGACY <c>"#### Send Time :"</c> / <c>"####Request :"</c> /
/// <c>"#### Replay:"</c> shape. That shape carries no <c>Action:</c> banner, no Request or Response
/// banner and no terminator, so a whole capture rendered as loose unstyled lines: nothing to fold, no
/// payload panel, no round trip. The text here goes to the single-argument
/// <c>BeforeSendRequest(request)</c> / <c>AfterReceiveReply(reply, status)</c> overloads instead — the
/// same seam <see cref="Client.RestApiClient"/> uses for a real call — which substitute the two
/// placeholders below and write the text through unchanged.
/// </para>
/// <para>
/// <b>There is deliberately no <c>Url:</c> section.</b> A cache read has no URL and no HTTP method, and
/// the renderer already answers a Request block without one by synthesizing no cURL at all — its
/// documented "the block is not an HTTP request" case. Inventing <c>[GET] redis://…</c> to fill it would
/// buy a URL in the block summary and pay for it with a replayable-looking command that means nothing.
/// </para>
/// <para>
/// <b>And no <c>Headers:</c> section</b>, which is where the renderer reads a response's status line
/// from. A cache read has no HTTP status, so the Response block takes the neutral border rather than a
/// fabricated 200 — the hit/miss answer is the payload itself.
/// </para>
/// </remarks>
public static class CacheLog
{
    /// <summary>
    /// Replaced by the inspector with the remote service action's display name. Only the single-argument
    /// <c>BeforeSendRequest</c> overload substitutes it, which is why the request half must go there.
    /// </summary>
    private const string ActionPlaceholder = "%%Action%%";

    /// <summary>
    /// Replaced by the inspector with the moment it writes the line, in the fixed
    /// <c>yyyy-MM-dd HH:mm:ss.fff</c> both halves are measured in. Substituted by the request overload
    /// and the reply overload alike, so each half is stamped when it is actually written — which is what
    /// makes the round trip on the rendered page real rather than nominal.
    /// </summary>
    private const string DateTimePlaceholder = "%%DateTime%%";

    // The grammar's own delimiters, declared here as the two sibling writers in this folder declare them
    // and as LogHtmlRenderer declares the reading half. Consolidating the four copies into
    // RestApiStringConstants is a known follow-up; it is not done here because it would touch three files
    // this change has no other reason to open.
    private const string Rule = "================";
    private const string RequestBodyOpen = "⸨";
    private const string RequestBodyClose = "⸩";
    private const string ResponseBodyOpen = "⟦";
    private const string ResponseBodyClose = "⟧";
    private const string Finished = "🔚";

    /// <summary>The section naming the cache that answered. Not <c>Url:</c> — see the remarks above.</summary>
    private const string CacheLabel = "Cache:";

    /// <summary>
    /// The request half: an action banner, the send stamp, the machine, which cache was asked, and the
    /// lookup key as the payload.
    /// </summary>
    /// <param name="cache">
    /// Which cache answered — e.g. <c>"Redis:10"</c>, the database index the remote service's
    /// <c>RedisDatabaseIndex</c> parameter selected.
    /// </param>
    /// <param name="key">The lookup key, as the request payload so it gets a copy/save panel of its own.</param>
    public static string Request(string cache, string key)
    {
        var cacheSection = string.IsNullOrWhiteSpace(cache)
            ? string.Empty
            : $"{CacheLabel}{br}{Rule}{br}{cache}{br2}";

        // Omitted rather than emitted empty, matching RestApiRequestExtensions: a delimited body with
        // nothing between the delimiters reads as "the remote service was sent nothing", which is a claim.
        var bodySection = string.IsNullOrEmpty(key)
            ? string.Empty
            : $"Body:{br}{Rule}{br}{RequestBodyOpen}{br}{key}{br}{RequestBodyClose}{br2}";

        return $"============================================================================================ Action: [{ActionPlaceholder}] ======================{br2}{br}" +
               $"##################### Request #####################{br2}" +
               $"Request Time:{br}{Rule}{br}" +
               $"{DateTimePlaceholder}{br2}" +
               $"MachineName:{br}{Rule}{br}" +
               $"{Environment.MachineName.ToUpper()}{br2}" +
               cacheSection +
               bodySection;
    }

    /// <summary>
    /// The reply half: the reply stamp and whatever the cache returned, closed with the terminator so a
    /// second transaction appended to the same file opens cleanly.
    /// </summary>
    /// <param name="payload">
    /// What came back. An empty result is written as the empty payload it is rather than omitted — on a
    /// cache read that IS the finding, and a Body panel showing <c>[]</c> says "miss" where a missing
    /// section would read as "not logged".
    /// </param>
    public static string Reply(string payload) =>
        $"##################### Response #####################{br2}" +
        $"Reply Time:{br}{Rule}{br}" +
        $"{DateTimePlaceholder}{br2}" +
        $"Body:{br}{Rule}{br}" +
        $"{ResponseBodyOpen}{br}{payload ?? string.Empty}{br}{ResponseBodyClose}{br2}{Finished}";
}
