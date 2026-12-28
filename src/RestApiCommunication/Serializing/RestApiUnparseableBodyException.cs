using System.Globalization;

namespace RestApiCommunication.Serializing;

/// <summary>
/// A deserializer's signal that the body it was handed is not the format it reads at all — a proxy's
/// HTML error page, a gateway 502, an arbitrary 200 carrying junk.
/// </summary>
/// <remarks>
/// Internal, and raised only to be caught one frame up by
/// <see cref="RestApiSerializeHelper"/>, which decides whether the operation wants it as a failure or
/// as <c>default</c>. It exists because the two answers used to be indistinguishable: the
/// <c>LooksLikeJson</c> guard returns <c>default</c> before Newtonsoft is handed anything, so this
/// class of failure never reached <c>ThrowErrorOnDeserializationError</c> and the caller received the
/// same <c>null</c> it gets for "the vendor has nothing for you".
/// <para>
/// <b>Deliberately not a <see cref="RestApiException"/>.</b>
/// <c>the base client layer.SummariseFailureText</c> walks past every <c>RestApiException</c> in the chain
/// to reach the first foreign exception and uses that message as the operator-facing detail — so
/// deriving from it would hide this reason and leave the remote-service error lookup a pair it can never
/// match.
/// </para>
/// <para>
/// <b>The message never quotes the body.</b> That detail is persisted:
/// <c>ErrorDetails</c> reaches <c>CustomAirMessage</c> and seeds the
/// remote service error-history row and the error-log entry an admin datatable surfaces. A vendor body in
/// that column is how a session token or a passenger document number ends up on a screen — the same
/// hazard that made <c>SummariseFailureText</c> refuse
/// <c>RestApiDeserializationException&lt;T&gt;.Message</c>. The shape of the answer is what diagnosis
/// needs; the payload itself is still written in full to the file and error logs by
/// <c>LogRestApiFailure</c>.
/// </para>
/// </remarks>
internal sealed class RestApiUnparseableBodyException : Exception
{
    private RestApiUnparseableBodyException(string message) : base(message) { }

    /// <summary>
    /// The signal for a body that failed the JSON shape check — used by the JSON and GraphQL
    /// deserializers, which share that check.
    /// </summary>
    internal static RestApiUnparseableBodyException NotJson(string body) => new(Describe("JSON", body));

    /// <summary>
    /// A body-free description: the format expected, how much arrived, and whether it looked like
    /// markup — which is the single most useful fact, because it names a proxy or WAF page rather than
    /// a vendor answer.
    /// </summary>
    private static string Describe(string format, string body)
    {
        // InvariantCulture, not the ambient one: under fa-IR an int renders with Persian-Indic digits,
        // and this string is grepped by operators and matched by the remote-service error table.
        var length = body.Length.ToString(CultureInfo.InvariantCulture);
        var shape = body.AsSpan().TrimStart() is ['<', ..] ? ", looks like markup" : string.Empty;

        return $"Response body is not {format} ({length} chars{shape})";
    }
}
