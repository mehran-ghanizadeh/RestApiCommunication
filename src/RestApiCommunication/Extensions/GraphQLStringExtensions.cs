using System.Globalization;

namespace RestApiCommunication.Extensions;

#nullable enable

/// <summary>
/// Escaping for values interpolated into a GraphQL document.
///
/// <para>
/// A GraphQL request travels through two escaping layers and only the outer one was ever handled:
/// <see cref="Serializing.Serializers.GraphQLCustomSerializer"/> hands the finished document to
/// Newtonsoft, which escapes it correctly as a JSON string. The document's OWN string literals were
/// built by raw interpolation, so a remote service value carrying a double quote closed the literal early
/// and the server rejected the query before it ever reached a resolver.
/// </para>
///
/// <para>
/// These values are not ours to sanitise — an <c>optionRefId</c> is an opaque blob the remote service built
/// and expects back byte-for-byte — so escaping must be reversible, never lossy.
/// </para>
/// </summary>
public static class GraphQLStringExtensions
{
    /// <summary>
    /// Escapes <paramref name="value"/> for use INSIDE a GraphQL string literal. The surrounding
    /// quotes belong to the caller's template; this only makes the characters between them safe.
    /// </summary>
    /// <remarks>
    /// Per the GraphQL StringValue grammar a literal must escape <c>\</c> and <c>"</c>, and may not
    /// contain a raw source character below U+0020 — those go out as <c>\b \f \n \r \t</c> or a
    /// <c>\uXXXX</c> sequence. Everything else, <c>/</c> and non-ASCII text included, is passed
    /// through untouched.
    /// </remarks>
    /// <param name="value">The raw value; <see langword="null"/> yields <see cref="string.Empty"/>.</param>
    public static string ToGraphQLString(this string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var first = IndexOfFirstEscapable(value);

        // Nearly every field — access codes, currencies, hotel codes — is already clean. Returning the
        // same instance keeps the no-op case free; only the rare dirty value pays for a builder.
        if (first < 0)
            return value;

        var escaped = new StringBuilder(value.Length + 16).Append(value, 0, first);

        for (var i = first; i < value.Length; i++)
        {
            var c = value[i];

            switch (c)
            {
                // The backslash case must exist alongside the quote case rather than run as a separate
                // pass before it: escaping quotes first would turn an input \" into \\" — the backslash
                // consumed as a literal backslash, the quote left free to close the literal.
                case '\\': escaped.Append("\\\\"); break;
                case '"': escaped.Append("\\\""); break;
                case '\n': escaped.Append("\\n"); break;
                case '\r': escaped.Append("\\r"); break;
                case '\t': escaped.Append("\\t"); break;
                case '\b': escaped.Append("\\b"); break;
                case '\f': escaped.Append("\\f"); break;
                default:
                    if (c < ' ')
                        escaped.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                    else
                        escaped.Append(c);
                    break;
            }
        }

        return escaped.ToString();
    }

    private static int IndexOfFirstEscapable(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];

            if (c is '"' or '\\' || c < ' ')
                return i;
        }

        return -1;
    }
}
