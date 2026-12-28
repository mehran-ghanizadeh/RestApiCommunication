using System;
using System.Collections.Generic;
using System.Security.Authentication;
using System.Text;

namespace RestApiCommunication.Utilities;

/// <summary>
/// Builds the cURL repro shown in the rendered remote service / public-API log.
/// </summary>
/// <remarks>
/// <para>
/// <b>This runs at RENDER time, not write time.</b> It used to take an <c>HttpRequestMessage</c> and
/// its output was embedded in the log file, which duplicated the headers and the entire body the same
/// file already carried in its <c>Headers:</c> and <c>Body:</c> sections — roughly doubling every POST
/// capture. The duplication was costly enough that three remote services set <c>SkipCurlGeneration</c> and
/// lost the repro altogether. It now builds from what the log itself holds, plus the
/// <see cref="CurlTransmitFacts"/> line for the handful of facts the file cannot carry.
/// </para>
/// <para>
/// <b>There is deliberately no masking here.</b> Whatever masking applies was applied at WRITE
/// time, by whichever writer produced the capture — <c>GetMessageHttpHeaders</c> for remote service
/// headers, <c>FormatHeaders</c> for the public-API log's, and <c>SensitiveBodyMasker</c> (through
/// <c>RestApiLogMasking.MaskIfEnabled</c>) for bodies. This class renders what the file holds.
/// <para>
/// Note what that does and does not promise. It is NOT that the file can never hold a secret: body
/// masking is conditional on the <c>MaskBodies</c> switch and the per-call <c>SkipBodyMasking</c>
/// opt-out, so a capture written with either turned off holds an unmasked body and the cURL will
/// carry it. That is the correct outcome — the repro has to match the capture beside it, and a second
/// masking rule here could only disagree with the first. The switch is the control; this is not.
/// </para>
/// </para>
/// </remarks>
public static class Curl
{
    // One width for every writer — see SensitiveBodyMasker.MaskToken. A local copy would be free to
    // drift from the body and header masks this command is assembled out of.
    private const string MaskedValue = SensitiveBodyMasker.MaskToken;

    /// <param name="headers">Name/value pairs read back from the log's <c>Headers:</c> section, already masked.</param>
    /// <param name="body">The logged request body, already masked, or null.</param>
    public static string Build(
        string method,
        string url,
        IReadOnlyList<(string Name, string Value)> headers,
        string body,
        in CurlTransmitFacts facts)
    {
        var sb = new StringBuilder("curl");

        try
        {
            sb.Append(" -X ").Append(string.IsNullOrWhiteSpace(method) ? "GET" : method.Trim().ToUpperInvariant());

            var contentType = AppendHeaders(sb, headers);
            AppendBody(sb, body, contentType, facts.GraphQl);

            sb.Append(" \"").Append(EscapeDoubleQuoted(url)).Append('"');

            if (facts.TimeoutSeconds is { } timeout)
                sb.Append(" --max-time ").Append(timeout);

            if (facts.Insecure)
                sb.Append(" -k");

            // Append(null) is a no-op, so the "_ => null" arm already carries the "emit nothing" intent
            // and needs no guard behind it.
            sb.Append(facts.Tls switch
            {
                SslProtocols.Tls13 => " --tlsv1.3",
                SslProtocols.Tls12 => " --tlsv1.2",
                _ => null
            });

            if (facts.Proxy)
                sb.Append(" --proxy \"").Append(MaskedValue).Append('"');
        }
        catch (Exception ex)
        {
            return $"<Unable to generate cURL: {ex.Message}>";
        }

        return sb.ToString();
    }

    /// <summary>Emits every header and returns the Content-Type value, which decides -d versus -F.</summary>
    private static string AppendHeaders(StringBuilder sb, IReadOnlyList<(string Name, string Value)> headers)
    {
        if (headers is null)
            return null;

        string contentType = null;

        foreach (var (name, value) in headers)
        {
            if (string.IsNullOrEmpty(name))
                continue;

            if (string.Equals(name, "Content-Type", StringComparison.OrdinalIgnoreCase))
                contentType = value;

            // User-Agent gets curl's own flag rather than a -H, matching what the write-time builder
            // emitted and what anyone reading the command expects to see.
            if (string.Equals(name, "User-Agent", StringComparison.OrdinalIgnoreCase))
            {
                sb.Append(" -A \"").Append(EscapeDoubleQuoted(value)).Append('"');
                continue;
            }

            sb.Append(" -H \"").Append(EscapeDoubleQuoted(name)).Append(": ").Append(EscapeDoubleQuoted(value)).Append('"');
        }

        return contentType;
    }

    private static void AppendBody(StringBuilder sb, string body, string contentType, bool graphQl)
    {
        if (string.IsNullOrEmpty(body))
            return;

        if (graphQl)
        {
            body = RegexHelper.Replace(body, @"\s*(?::|,|\{|\}|\[|\])\s*", match => match.Value.Trim());
            body = RegexHelper.Replace(body, @"(?<=[""][^""]*[""]|[^""])(\s{2,})", " ");
        }

        var multipart = contentType is not null &&
                        contentType.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase);

        sb.Append(multipart ? " -F '" : " -d '").Append(EscapeSingleQuoted(body)).Append('\'');
    }

    /// <summary>
    /// Escapes a value going inside a double-quoted shell argument.
    /// </summary>
    /// <remarks>
    /// The panel this text lands in carries a <b>Copy</b> button, and for a public-API capture the
    /// values are client-controlled: <c>PublicApiLoggingMiddleware.FormatHeaders</c> writes every
    /// non-sensitive request header verbatim, and the <c>Url:</c> line embeds the host and query string.
    /// A header value of <c>a" ; id ; echo "</c> would otherwise close the quote and append commands to
    /// whatever a developer pastes into a shell mid-incident. Control characters are dropped rather than
    /// escaped — a newline inside a header value cannot be represented in a one-line repro anyway, and
    /// leaving it in would split the command.
    /// </remarks>
    private static string EscapeDoubleQuoted(string value)
    {
        if (string.IsNullOrEmpty(value))
            return value;

        var sb = new StringBuilder(value.Length + 8);

        foreach (var c in value)
        {
            if (char.IsControl(c))
                continue;

            // Inside double quotes a shell still expands $ and `, and \ escapes the next character.
            if (c is '"' or '\\' or '$' or '`')
                sb.Append('\\');

            sb.Append(c);
        }

        return sb.ToString();
    }

    /// <summary>
    /// Escapes a value going inside a single-quoted shell argument, where the only metacharacter is the
    /// quote itself — closed, escaped, and reopened in the POSIX idiom.
    /// </summary>
    private static string EscapeSingleQuoted(string value) =>
        string.IsNullOrEmpty(value) ? value : value.Replace("'", "'\\''");
}
