namespace RestApiCommunication.LogViewer;

/// <summary>
/// HTML text escaping for the log viewer.
/// </summary>
/// <remarks>
/// Deliberately not <see cref="System.Net.WebUtility.HtmlEncode(string)"/>: that also turns every
/// non-ASCII character into a numeric entity, which would mangle the Persian and Arabic text that
/// appears in hotel and passenger payloads into unreadable (and much larger) output. The page
/// declares UTF-8, so only the four characters that are structurally significant need escaping.
/// <para>
/// Escaping is a correctness requirement here, not hygiene: remote service responses regularly *are* HTML
/// — an nginx 504 page, a WAF block page, a login form — and those must render as visible text.
/// </para>
/// </remarks>
internal static class LogHtmlText
{
    internal static string Escape(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var sb = new StringBuilder(value.Length + 16);
        AppendEscaped(sb, value);
        return sb.ToString();
    }

    internal static void AppendEscaped(StringBuilder sb, string value)
    {
        if (string.IsNullOrEmpty(value))
            return;

        AppendEscaped(sb, value, 0, value.Length);
    }

    internal static void AppendEscaped(StringBuilder sb, string value, int start, int length)
    {
        if (string.IsNullOrEmpty(value) || length <= 0)
            return;

        // Clamp rather than throw: every caller is a scanner working from indices it computed itself,
        // and a viewer must not fail on an off-by-one in the middle of a 3 MB payload.
        if (start < 0)
            start = 0;
        if (start >= value.Length)
            return;
        if (start + length > value.Length)
            length = value.Length - start;

        var end = start + length;
        for (var i = start; i < end; i++)
        {
            var c = value[i];
            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"': sb.Append("&quot;"); break;
                default: sb.Append(c); break;
            }
        }
    }
}
