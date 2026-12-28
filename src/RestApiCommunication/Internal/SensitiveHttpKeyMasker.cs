using System;
using System.Linq;

namespace RestApiCommunication.Internal;

/// <summary>
/// The single physical list backing sensitive-key detection for HTTP-shaped keys (headers, form
/// fields, cookies, query string) — used by the outbound log masking in
/// <c>RestApiCommunication.Extensions.RestApiHttpMessageExtensions</c> and
/// <c>RestApiCommunication.Utilities.Curl</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this lives here:</b> the masker is a small, dependency-free class, so keeping it inside
/// RestApiCommunication avoids pulling any other library into this one or into its consumers.
/// </para>
/// <para>
/// <b>Why the matching rule itself is a raw, case-insensitive SUBSTRING match (same as
/// <see cref="Common.SensitiveKeyMasker"/>, unlike <c>Common.SqlParameterMasker</c>):</b> this is
/// deliberately correct for THIS key shape — an HTTP header, cookie, form field or query key is
/// overwhelmingly likely to be named after exactly what it holds ("Authorization", "X-Api-Key",
/// "Set-Cookie", …), unlike a SQL parameter name built by concatenating column/property words
/// ("PassengerId" containing "pass"). Do NOT add normalization (stripping "-"/"_", the
/// <c>SqlParameterMasker</c> approach) to this method: <see cref="Common.SensitiveKeyMasker"/>
/// forwards here for its four existing <c>LogService</c> inbound call sites
/// (header/cookie/form/query-string capture in <c>CaptureRequest</c>), and changing the matching
/// ALGORITHM here would silently change THEIR behavior too — out of scope for the outbound-log fix
/// this class was extracted for, and already governed for the (different) SQL-parameter-name shape
/// by the SQL-parameter masking rules. Where a term
/// needs more than one separator style covered, list it once per style (see
/// "apikey"/"api-key"/"api_key" below) instead of normalizing.
/// </para>
/// </remarks>
public static class SensitiveHttpKeyMasker
{
    // Mirrors Common.SensitiveKeyMasker's original list, plus two additions made for the outbound
    // call-log fix:
    //   - "cookie": Cookie/Set-Cookie carry an opaque, wholesale session/auth blob under a header
    //     NAME that (unlike "authorization" or "apikey") never itself said "sensitive" before this
    //     entry — required to mask Set-Cookie/set-cookie, and incidentally closes a pre-existing
    //     gap in LogService.CaptureServerVariables's raw request-header dump, which never matched
    //     a bare "Cookie" header either.
    //   - "api_key": the underscore spelling of the already-covered apikey/api-key pair, added for
    //     parity across the three common separator styles (none / hyphen / underscore).
    // Both are full, specific, unambiguous terms: no
    // HTTP-shaped key in this codebase collides with "cookie" or "api_key" by accident the way SQL
    // parameter names collided with the short fragment "pass". Deliberately NOT chased here:
    // hyphen/underscore variants of every other term (e.g. "credit-card", "card_number") — no task
    // requirement forced them and an unbounded separator sweep across the whole list is its own
    // piece of scope, so it is left for later.
    //   - "subscription-key" (and its none/underscore spellings): Azure API Management's
    //     Ocp-Apim-Subscription-Key is an API key under a name none of the terms above match — the
    //     one remote service log wrote it in full. Bare "subscription" is NOT the term: it
    //     would also mask SubscriptionCard* keys, which carry no credential.
    private static readonly string[] sensitiveKeys =
        { "password", "passwd", "pwd", "pass", "token", "secret", "apikey", "api-key", "api_key",
          "subscription-key", "subscriptionkey", "subscription_key",
          "creditcard", "cardnumber", "cvv", "authorization", "cookie" };

    public static bool IsSensitiveKey(string key) =>
        !string.IsNullOrEmpty(key) && sensitiveKeys.Any(k => key.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0);
}
