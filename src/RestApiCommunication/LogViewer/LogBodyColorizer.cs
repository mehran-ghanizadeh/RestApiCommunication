using static RestApiCommunication.LogViewer.LogHtmlText;

namespace RestApiCommunication.LogViewer;

/// <summary>
/// Turns one captured request/response body into a colorized HTML fragment.
/// </summary>
/// <remarks>
/// Both tokenizers <b>scan, they do not parse</b>. Captured bodies are frequently not well-formed —
/// a remote service truncates at a gateway timeout, a WAF splices an HTML block into a JSON response, an
/// XML payload arrives with an unescaped ampersand. A parser would reject those outright and the
/// viewer would show nothing; a scanner colours what it recognizes and drops back to plain escaped
/// text from the point it loses the thread. Neither method throws, and neither can lose input:
/// every byte reaches the output either inside a span or beside one.
/// </remarks>
internal static class LogBodyColorizer
{
    /// <summary>
    /// Above this, the body is escaped but not tokenized — the last resort when even the tree is out.
    /// </summary>
    /// <remarks>
    /// Raised from 512,000 with <see cref="LogBodyTree.MaxTreeChars"/>, and for the same reason:
    /// the two caps compound. A body over both does not degrade to "flat but coloured", it degrades to
    /// escaped text with no markup at all, which is what a 3.2 MB search response used to render as.
    /// Keeping this at or above the tree budget means the fallback is only ever reached by a payload the
    /// tree genuinely could not parse, rather than by one that was merely large.
    /// </remarks>
    internal const int MaxColorizeChars = 4_000_000;

    /// <summary>Written by RestApiResponseExtensions when LogResponseBodyOnlyOnFailure suppresses a 2xx body.</summary>
    private const string OmittedBodyPrefix = "<response body omitted";

    internal static string Colorize(string body)
    {
        if (string.IsNullOrEmpty(body))
            return string.Empty;

        // A BOM or zero-width prefix is not whitespace as far as char.IsWhiteSpace is concerned, so it
        // would both defeat the sniff below and then trip the tree emitters. Strip it once, up front.
        body = body.TrimStart('﻿', '​', '‎', '‏');

        var first = 0;
        while (first < body.Length && char.IsWhiteSpace(body[first]))
            first++;

        if (first == body.Length)
            return Escape(body);

        // A placeholder, not a payload — it only looks like markup because of its angle brackets.
        if (string.CompareOrdinal(body, first, OmittedBodyPrefix, 0, OmittedBodyPrefix.Length) == 0)
            return "<span class=\"mu\">" + Escape(body) + "</span>";

        if (body.Length > MaxColorizeChars)
            return Escape(body);

        // Prefer the beautified, per-node collapsible tree. It is strict about structure, so a
        // truncated or spliced payload falls back to the flat scan below rather than rendering nothing.
        return body[first] switch
        {
            '<' => LogBodyTree.TryRenderXml(body, out var xmlTree) ? xmlTree : Xml(body),
            '{' or '[' => LogBodyTree.TryRenderJson(body, out var jsonTree) ? jsonTree : Json(body),
            _ => LooksFormUrlEncoded(body.Trim()) ? Form(body)
               : LooksDelimitedKey(body) ? DelimitedKey(body)
               : Escape(body)
        };
    }

    /// <summary>
    /// Extension a saved payload should carry, from the same sniff <see cref="Colorize"/> uses — so a
    /// downloaded body opens in the right tool instead of always landing as .txt.
    /// </summary>
    internal static string FileExtension(string body)
    {
        if (string.IsNullOrEmpty(body))
            return "txt";

        body = body.TrimStart('﻿', '​', '‎', '‏');

        var first = 0;
        while (first < body.Length && char.IsWhiteSpace(body[first]))
            first++;

        if (first == body.Length)
            return "txt";

        return body[first] switch
        {
            '{' or '[' => "json",
            // An HTML error page from something in front of the API is not XML and should not open as it.
            '<' => LooksHtml(body, first) ? "htm" : "xml",
            _ => "txt"
        };
    }

    private static bool LooksHtml(string body, int first)
    {
        var head = body.Length - first > 512 ? body.Substring(first, 512) : body[first..];

        return head.StartsWith("<html", StringComparison.OrdinalIgnoreCase)
            || head.Contains("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase);
    }

    #region Form-urlencoded and query strings

    /// <summary>Form bodies are small; past this it is something else that happens to contain '='.</summary>
    private const int MaxFormChars = 8192;

    /// <summary>A form field name is short. This is the test that keeps base64 out — see the remarks.</summary>
    private const int MaxFieldNameLength = 64;

    /// <summary>
    /// Whether the payload is <c>key=value&amp;key=value</c>. Detected from the text, like every other
    /// shape here — a remote service will send a form body under <c>text/plain</c> as readily as under
    /// <c>application/x-www-form-urlencoded</c>.
    /// </summary>
    /// <remarks>
    /// The field-name check is doing real work: a JWT or any base64 blob also has no whitespace and
    /// often ends in <c>=</c> padding, so "contains '=' and no spaces" alone would colour a token as
    /// though it were a form. Requiring the text before the first <c>=</c> to be short and
    /// identifier-shaped excludes those, since their sole <c>=</c> sits hundreds of characters in.
    /// </remarks>
    private static bool LooksFormUrlEncoded(string text)
    {
        if (text.Length is 0 or > MaxFormChars)
            return false;

        if (text[0] is '<' or '{' or '[')
            return false;

        // Percent-encoding means a genuine form body carries no raw whitespace at all.
        foreach (var c in text)
            if (char.IsWhiteSpace(c))
                return false;

        var firstEquals = text.IndexOf('=');
        if (firstEquals <= 0 || firstEquals > MaxFieldNameLength)
            return false;

        for (var i = 0; i < firstEquals; i++)
        {
            var c = text[i];
            if (!char.IsLetterOrDigit(c) && c is not ('_' or '-' or '.' or '[' or ']' or '%'))
                return false;
        }

        return true;
    }

    private static string Form(string body)
    {
        var start = 0;
        while (start < body.Length && char.IsWhiteSpace(body[start]))
            start++;

        var end = body.Length;
        while (end > start && char.IsWhiteSpace(body[end - 1]))
            end--;

        var sb = new StringBuilder(body.Length * 2);

        AppendEscaped(sb, body, 0, start);
        AppendQuery(sb, body[start..end]);
        AppendEscaped(sb, body, end, body.Length - end);

        return sb.ToString();
    }

    /// <summary>
    /// Emits <c>key=value&amp;key=value</c> with the separators coloured apart from the pairs, so the
    /// shape of a form body or a query string is legible at a glance instead of being one long run.
    /// Shared by form bodies, the <c>Url:</c> line and the URLs inside a cURL command.
    /// </summary>
    internal static void AppendQuery(StringBuilder sb, string query)
    {
        var i = 0;

        while (i < query.Length)
        {
            if (query[i] is '&' or ';')
            {
                // Escaped, not appended raw: a bare '&' is invalid HTML and "a=1&size=2" would have the
                // parser hunting for an entity.
                sb.Append("<span class=\"qs\">");
                AppendEscaped(sb, query, i, 1);
                sb.Append("</span>");
                i++;
                continue;
            }

            var segmentEnd = i;
            while (segmentEnd < query.Length && query[segmentEnd] is not ('&' or ';'))
                segmentEnd++;

            var equals = query.IndexOf('=', i);
            if (equals < 0 || equals >= segmentEnd)
            {
                // A valueless flag such as "?debug" is still a name.
                sb.Append("<span class=\"qk\">");
                AppendEscaped(sb, query, i, segmentEnd - i);
                sb.Append("</span>");
            }
            else
            {
                sb.Append("<span class=\"qk\">");
                AppendEscaped(sb, query, i, equals - i);
                sb.Append("</span><span class=\"qe\">=</span><span class=\"qv\">");
                AppendEscaped(sb, query, equals + 1, segmentEnd - equals - 1);
                sb.Append("</span>");
            }

            i = segmentEnd;
        }
    }

    #endregion Form-urlencoded and query strings

    #region XML / SOAP

    private static string Xml(string s)
    {
        var sb = new StringBuilder(s.Length + (s.Length / 2));
        var i = 0;

        while (i < s.Length)
        {
            var lt = s.IndexOf('<', i);
            if (lt < 0)
            {
                AppendEscaped(sb, s, i, s.Length - i);
                break;
            }

            if (lt > i)
                AppendEscaped(sb, s, i, lt - i); // text node

            if (StartsWith(s, lt, "<!--")) { i = Delimited(sb, s, lt, "-->", "xc"); continue; }
            if (StartsWith(s, lt, "<![CDATA[")) { i = Delimited(sb, s, lt, "]]>", "xc"); continue; }
            if (StartsWith(s, lt, "<?")) { i = Delimited(sb, s, lt, "?>", "xp"); continue; }
            if (StartsWith(s, lt, "<!")) { i = Delimited(sb, s, lt, ">", "xp"); continue; }

            i = AppendTag(sb, s, lt);
        }

        return sb.ToString();
    }

    /// <summary>Emits [start .. closing] as one span; an unterminated construct takes the rest of the input.</summary>
    private static int Delimited(StringBuilder sb, string s, int start, string closing, string cssClass)
    {
        var at = s.IndexOf(closing, start, StringComparison.Ordinal);
        var end = at < 0 ? s.Length : at + closing.Length;

        sb.Append("<span class=\"").Append(cssClass).Append("\">");
        AppendEscaped(sb, s, start, end - start);
        sb.Append("</span>");
        return end;
    }

    /// <summary>
    /// Emits the tag at <paramref name="lt"/> — brackets, name, attribute names and values, each in its
    /// own span — and returns the index just past it. Shared with <see cref="LogBodyTree"/> so
    /// the flat and tree renderers colour a tag identically.
    /// </summary>
    internal static int AppendTag(StringBuilder sb, string s, int lt)
    {
        // Find the '>' that closes this tag, ignoring any inside attribute values. A '<' before it
        // means the tag was never closed (truncated capture), so bail rather than swallow the rest.
        var end = -1;
        var quote = '\0';
        for (var k = lt + 1; k < s.Length; k++)
        {
            var ch = s[k];
            if (quote != '\0')
            {
                if (ch == quote)
                    quote = '\0';
                continue;
            }

            if (ch is '"' or '\'') { quote = ch; continue; }
            if (ch == '>') { end = k; break; }
            if (ch == '<') break;
        }

        if (end < 0)
        {
            sb.Append("<span class=\"xp\">&lt;</span>");
            return lt + 1;
        }

        var p = lt + 1;

        sb.Append("<span class=\"xp\">&lt;");
        if (p < end && s[p] == '/')
        {
            sb.Append('/');
            p++;
        }
        sb.Append("</span>");

        var nameStart = p;
        while (p < end && !char.IsWhiteSpace(s[p]) && s[p] != '/')
            p++;
        if (p > nameStart)
        {
            sb.Append("<span class=\"xt\">");
            AppendEscaped(sb, s, nameStart, p - nameStart);
            sb.Append("</span>");
        }

        while (p < end)
        {
            var wsStart = p;
            while (p < end && char.IsWhiteSpace(s[p]))
                p++;
            if (p > wsStart)
                AppendEscaped(sb, s, wsStart, p - wsStart); // keep the author's spacing

            if (p >= end)
                break;

            if (s[p] == '/')
            {
                sb.Append("<span class=\"xp\">/</span>");
                p++;
                continue;
            }

            var attrStart = p;
            while (p < end && !char.IsWhiteSpace(s[p]) && s[p] != '=' && s[p] != '/')
                p++;

            if (p == attrStart)
            {
                // Consumed nothing — emit the character and move on, so a malformed tag can never spin.
                AppendEscaped(sb, s, p, 1);
                p++;
                continue;
            }

            sb.Append("<span class=\"xa\">");
            AppendEscaped(sb, s, attrStart, p - attrStart);
            sb.Append("</span>");

            if (p >= end || s[p] != '=')
                continue;

            sb.Append("<span class=\"xp\">=</span>");
            p++;

            var valueStart = p;
            if (p < end && (s[p] is '"' or '\''))
            {
                var q = s[p];
                p++;
                while (p < end && s[p] != q)
                    p++;
                if (p < end)
                    p++; // closing quote
            }
            else
            {
                while (p < end && !char.IsWhiteSpace(s[p]) && s[p] != '/')
                    p++;
            }

            if (p > valueStart)
            {
                sb.Append("<span class=\"xv\">");
                AppendEscaped(sb, s, valueStart, p - valueStart);
                sb.Append("</span>");
            }
        }

        sb.Append("<span class=\"xp\">&gt;</span>");
        return end + 1;
    }

    #endregion XML / SOAP

    #region JSON

    private static string Json(string s)
    {
        var sb = new StringBuilder(s.Length + (s.Length / 2));
        var i = 0;
        var plainStart = 0;

        while (i < s.Length)
        {
            var c = s[i];

            if (c == '"')
            {
                FlushPlain(sb, s, plainStart, i);
                var end = ScanJsonString(s, i);
                if (end < 0)
                    end = s.Length; // unterminated — the flat renderer takes what is there
                // A string followed by ':' is a property name; anything else is a value.
                sb.Append(NextNonWhitespaceIs(s, end, ':') ? "<span class=\"jk\">" : "<span class=\"js\">");
                AppendEscaped(sb, s, i, end - i);
                sb.Append("</span>");
                i = plainStart = end;
                continue;
            }

            if (c is '-' or '+' || (c >= '0' && c <= '9'))
            {
                FlushPlain(sb, s, plainStart, i);
                var end = i;
                while (end < s.Length && (s[end] is '-' or '+' or '.' or 'e' or 'E' || (s[end] >= '0' && s[end] <= '9')))
                    end++;
                sb.Append("<span class=\"jn\">");
                AppendEscaped(sb, s, i, end - i);
                sb.Append("</span>");
                i = plainStart = end;
                continue;
            }

            if (c is 't' or 'f' or 'n')
            {
                var literal = MatchJsonLiteral(s, i);
                if (literal > 0)
                {
                    FlushPlain(sb, s, plainStart, i);
                    sb.Append("<span class=\"jl\">");
                    AppendEscaped(sb, s, i, literal);
                    sb.Append("</span>");
                    i = plainStart = i + literal;
                    continue;
                }
            }

            if (c is '{' or '}' or '[' or ']' or ',' or ':')
            {
                FlushPlain(sb, s, plainStart, i);
                sb.Append("<span class=\"jp\">").Append(c).Append("</span>");
                i = plainStart = i + 1;
                continue;
            }

            i++;
        }

        FlushPlain(sb, s, plainStart, s.Length);
        return sb.ToString();
    }

    /// <summary>Index just past the closing quote, honouring backslash escapes; -1 if unterminated.</summary>
    internal static int ScanJsonString(string s, int openingQuote)
    {
        var i = openingQuote + 1;
        while (i < s.Length)
        {
            if (s[i] == '\\')
            {
                i += 2;
                continue;
            }

            if (s[i] == '"')
                return i + 1;

            i++;
        }

        return -1;
    }

    private static bool NextNonWhitespaceIs(string s, int from, char expected)
    {
        for (var i = from; i < s.Length; i++)
        {
            if (char.IsWhiteSpace(s[i]))
                continue;

            return s[i] == expected;
        }

        return false;
    }

    /// <summary>Length of the JSON literal starting at <paramref name="i"/>, or 0.</summary>
    internal static int MatchJsonLiteral(string s, int i)
    {
        foreach (var literal in JsonLiterals)
        {
            if (i + literal.Length > s.Length)
                continue;
            if (string.CompareOrdinal(s, i, literal, 0, literal.Length) != 0)
                continue;

            // Reject "nullable" / "trueish": a literal must not run into an identifier.
            var after = i + literal.Length;
            if (after < s.Length && (char.IsLetterOrDigit(s[after]) || s[after] == '_'))
                continue;

            return literal.Length;
        }

        return 0;
    }

    private static readonly string[] JsonLiterals = ["true", "false", "null"];

    #endregion JSON

    #region Delimited key

    /// <summary>Longest payload the key sniff will consider. A key is short; a payload that is not, is not one.</summary>
    private const int MaxKeyChars = 64;

    /// <summary>
    /// Whether the payload is a single delimited identifier — a cache key like
    /// <c>2026-08-12-THR-KIH</c>, which is what a cache-read capture carries as its request body.
    /// </summary>
    /// <remarks>
    /// Content-sniffed like every other shape here, and deliberately strict, because a hyphen is the most
    /// ordinary character in free text: the whole payload must be ONE short whitespace-free run of
    /// alphanumeric segments joined by single separators. That excludes prose (whitespace), JSON and XML
    /// (their own arms, and the braces would fail here anyway), and a JWT or a base64 blob (length, and
    /// the characters outside the set). What it does also match — a GUID, an ISO timestamp, a
    /// hyphenated slug — is a payload for which the same tinting is an improvement rather than a
    /// misreading, which is the test for a sniff this loose being acceptable.
    /// </remarks>
    private static bool LooksDelimitedKey(string body)
    {
        var from = 0;
        while (from < body.Length && char.IsWhiteSpace(body[from]))
            from++;

        var to = body.Length;
        while (to > from && char.IsWhiteSpace(body[to - 1]))
            to--;

        var length = to - from;
        if (length is < 3 or > MaxKeyChars)
            return false;

        // A leading or trailing separator, or two in a row, means this is punctuation in text rather than
        // the joins of an identifier.
        if (IsKeySeparator(body[from]) || IsKeySeparator(body[to - 1]))
            return false;

        var separators = 0;
        var previousWasSeparator = false;

        for (var i = from; i < to; i++)
        {
            var c = body[i];

            if (IsKeySeparator(c))
            {
                if (previousWasSeparator)
                    return false;

                separators++;
                previousWasSeparator = true;
                continue;
            }

            if (!IsKeyChar(c))
                return false;

            previousWasSeparator = false;
        }

        // Two segments is a pair like "THR-KIH" — real, but indistinguishable from an ordinary hyphenated
        // word, so the tinting is not worth the false positives. Three is where a key starts to look like one.
        return separators >= 2;
    }

    private static bool IsKeySeparator(char c) => c is '-' or ':' or '_';

    private static bool IsKeyChar(char c) => c is >= '0' and <= '9' or >= 'A' and <= 'Z' or >= 'a' and <= 'z';

    /// <summary>
    /// Colorizes a delimited key: a leading <c>yyyy-MM-dd</c> as one date, then each segment by whether it
    /// is numeric or a code, with the joins picked out the way a form body's <c>&amp;</c> and <c>=</c> are.
    /// </summary>
    private static string DelimitedKey(string body)
    {
        var from = 0;
        while (from < body.Length && char.IsWhiteSpace(body[from]))
            from++;

        var to = body.Length;
        while (to > from && char.IsWhiteSpace(body[to - 1]))
            to--;

        var sb = new StringBuilder(body.Length * 4);

        AppendEscaped(sb, body, 0, from);

        var i = from;

        // The date is emitted whole, inner hyphens included, so it reads as one value rather than as three
        // numbers that happen to be adjacent — which is the difference between seeing a departure date and
        // seeing the first three segments of a key.
        if (StartsWithIsoDate(body, i, to))
        {
            sb.Append("<span class=\"kd\">");
            AppendEscaped(sb, body, i, 10);
            sb.Append("</span>");
            i += 10;
        }

        while (i < to)
        {
            if (IsKeySeparator(body[i]))
            {
                sb.Append("<span class=\"ks\">");
                AppendEscaped(sb, body, i, 1);
                sb.Append("</span>");
                i++;
                continue;
            }

            var segment = i;
            var digitsOnly = true;

            while (i < to && !IsKeySeparator(body[i]))
            {
                if (body[i] is < '0' or > '9')
                    digitsOnly = false;

                i++;
            }

            sb.Append(digitsOnly ? "<span class=\"kn\">" : "<span class=\"kc\">");
            AppendEscaped(sb, body, segment, i - segment);
            sb.Append("</span>");
        }

        AppendEscaped(sb, body, to, body.Length - to);
        return sb.ToString();
    }

    /// <summary>
    /// Whether <c>[at, to)</c> opens with <c>dddd-dd-dd</c> followed by a separator or the end — the shape
    /// every flight cache key in this repo starts with.
    /// </summary>
    private static bool StartsWithIsoDate(string s, int at, int to)
    {
        if (at + 10 > to)
            return false;

        for (var i = 0; i < 10; i++)
        {
            var c = s[at + i];
            var expectDash = i is 4 or 7;

            if (expectDash ? c != '-' : c is < '0' or > '9')
                return false;
        }

        return at + 10 == to || IsKeySeparator(s[at + 10]);
    }

    #endregion Delimited key

    #region Stack trace

    /// <summary>
    /// Colorizes a .NET exception dump: the header lines that name a type and carry a message, and the
    /// <c>at …</c> frames under them.
    /// </summary>
    /// <remarks>
    /// Deliberately minimal, and line-based rather than a parse. A stack trace has no grammar worth
    /// enforcing — a remote service's exception message can contain anything, including text that looks like a
    /// frame — so every rule here is local to one line and every unrecognized line falls through escaped
    /// and verbatim, the same contract the flat colorizer offers.
    /// <para>
    /// The one split worth the code is <b>namespace from member</b>: a .NET frame is mostly namespace, and
    /// what you read scanning down a trace is the method names. Muting the qualifier is what makes the
    /// column of members legible.
    /// </para>
    /// </remarks>
    internal static string StackTrace(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        if (text.Length > MaxColorizeChars)
            return Escape(text);

        var sb = new StringBuilder(text.Length + (text.Length / 3));
        var start = 0;

        while (start <= text.Length)
        {
            var newline = text.IndexOf('\n', start);
            var lineEnd = newline < 0 ? text.Length : newline;

            // \r is kept out of the token spans and re-emitted with the break, so CRLF input round-trips.
            var contentEnd = lineEnd > start && text[lineEnd - 1] == '\r' ? lineEnd - 1 : lineEnd;

            AppendTraceLine(sb, text, start, contentEnd);

            if (newline < 0)
                break;

            AppendEscaped(sb, text, contentEnd, lineEnd - contentEnd);
            sb.Append('\n');
            start = newline + 1;
        }

        return sb.ToString();
    }

    private static void AppendTraceLine(StringBuilder sb, string s, int from, int to)
    {
        if (to <= from)
            return;

        var at = from;
        while (at < to && char.IsWhiteSpace(s[at]))
            at++;

        // The indent is structure — it is what makes frames read as subordinate to their header — so it is
        // emitted before any span opens rather than folded into one.
        AppendEscaped(sb, s, from, at - from);

        if (StartsWith(s, at, "at ") || StartsWith(s, at, "--- "))
        {
            AppendFrameLine(sb, s, at, to);
            return;
        }

        AppendExceptionHeaderLine(sb, s, at, to);
    }

    /// <summary>An <c>at Namespace.Type.Method(args) in file:line N</c> frame, or an <c>--- … ---</c> marker.</summary>
    private static void AppendFrameLine(StringBuilder sb, string s, int from, int to)
    {
        // "--- End of stack trace from previous location ---" and friends: a boundary, not a frame.
        if (s[from] == '-')
        {
            sb.Append("<span class=\"ef\">");
            AppendEscaped(sb, s, from, to - from);
            sb.Append("</span>");
            return;
        }

        sb.Append("<span class=\"ek\">at</span> ");

        var i = from + 3;
        var open = s.IndexOf('(', i);

        // A frame with no argument list at all — inlined or trimmed. Still worth splitting qualifier from
        // member, which is the only reason this is not just an escape.
        if (open < 0 || open >= to)
        {
            AppendQualifiedName(sb, s, i, to);
            return;
        }

        AppendQualifiedName(sb, s, i, open);

        var close = FindMatchingParen(s, open, to);

        sb.Append("<span class=\"ep\">(</span>");
        AppendFrameArguments(sb, s, open + 1, close);
        sb.Append("<span class=\"ep\">)</span>");

        if (close >= to)
            return;

        AppendFrameLocation(sb, s, close + 1, to);
    }

    /// <summary>
    /// <c>Namespace.Type.Member</c> — everything up to the last '.' muted, the member left in the method
    /// colour. Generic suffixes (<c>RunSync[T]</c>, <c>Task`1</c>) travel with the member.
    /// </summary>
    private static void AppendQualifiedName(StringBuilder sb, string s, int from, int to)
    {
        if (to <= from)
            return;

        // Searched from the right, and only outside a generic argument list: the last '.' of
        // "Foo.Bar[System.String]" belongs to the type argument, not to the member.
        var split = -1;
        var depth = 0;

        for (var i = to - 1; i >= from; i--)
        {
            var c = s[i];

            if (c is ']' or '>')
                depth++;
            else if (c is '[' or '<')
                depth--;
            else if (c == '.' && depth == 0)
            {
                split = i;
                break;
            }
        }

        if (split < 0)
        {
            sb.Append("<span class=\"em\">");
            AppendEscaped(sb, s, from, to - from);
            sb.Append("</span>");
            return;
        }

        sb.Append("<span class=\"eq\">");
        AppendEscaped(sb, s, from, split + 1 - from);
        sb.Append("</span><span class=\"em\">");
        AppendEscaped(sb, s, split + 1, to - split - 1);
        sb.Append("</span>");
    }

    /// <summary>
    /// The comma-separated <c>Type name</c> pairs inside a frame's parentheses — the type coloured, the
    /// parameter name left plain.
    /// </summary>
    private static void AppendFrameArguments(StringBuilder sb, string s, int from, int to)
    {
        var i = from;

        while (i < to)
        {
            // Split on top-level commas only, so Dictionary<string, int> stays one argument.
            var depth = 0;
            var argEnd = i;

            while (argEnd < to)
            {
                var c = s[argEnd];

                if (c is '<' or '[')
                    depth++;
                else if (c is '>' or ']')
                    depth--;
                else if (c == ',' && depth == 0)
                    break;

                argEnd++;
            }

            AppendFrameArgument(sb, s, i, argEnd);

            if (argEnd >= to)
                return;

            sb.Append("<span class=\"ep\">,</span>");
            i = argEnd + 1;
        }
    }

    private static void AppendFrameArgument(StringBuilder sb, string s, int from, int to)
    {
        var lead = from;
        while (lead < to && char.IsWhiteSpace(s[lead]))
            lead++;

        AppendEscaped(sb, s, from, lead - from);

        if (lead >= to)
            return;

        // "HttpClient client" — the type is everything up to the last space, the name what follows. An
        // argument with no space is all type (a trimmed dump), which is the safe reading: colouring a name
        // as a type is invisible, colouring a type as a name loses the token that identifies the overload.
        var space = s.LastIndexOf(' ', to - 1, to - lead);

        if (space <= lead)
        {
            sb.Append("<span class=\"ep\">");
            AppendEscaped(sb, s, lead, to - lead);
            sb.Append("</span>");
            return;
        }

        sb.Append("<span class=\"ep\">");
        AppendEscaped(sb, s, lead, space - lead);
        sb.Append("</span>");
        AppendEscaped(sb, s, space, to - space);
    }

    /// <summary>The <c>in C:\path\File.cs:line 42</c> tail, when the dump was built with symbols.</summary>
    private static void AppendFrameLocation(StringBuilder sb, string s, int from, int to)
    {
        var lead = from;
        while (lead < to && char.IsWhiteSpace(s[lead]))
            lead++;

        AppendEscaped(sb, s, from, lead - from);

        if (lead >= to)
            return;

        if (!StartsWith(s, lead, "in "))
        {
            AppendEscaped(sb, s, lead, to - lead);
            return;
        }

        sb.Append("<span class=\"ek\">in</span> ");

        // The trailing line number is the one part of a location worth picking out of the path.
        var lineAt = s.LastIndexOf(":line ", to - 1, to - lead, StringComparison.Ordinal);

        if (lineAt < 0)
        {
            sb.Append("<span class=\"ef\">");
            AppendEscaped(sb, s, lead + 3, to - lead - 3);
            sb.Append("</span>");
            return;
        }

        sb.Append("<span class=\"ef\">");
        AppendEscaped(sb, s, lead + 3, lineAt - lead - 3);
        sb.Append(":line </span><span class=\"en\">");
        AppendEscaped(sb, s, lineAt + 6, to - lineAt - 6);
        sb.Append("</span>");
    }

    /// <summary>
    /// A header line: <c>Namespace.TypeException: the message</c>, optionally behind a <c>---&gt;</c>
    /// inner-exception arrow.
    /// </summary>
    private static void AppendExceptionHeaderLine(StringBuilder sb, string s, int from, int to)
    {
        var i = from;

        if (StartsWith(s, i, "---> "))
        {
            sb.Append("<span class=\"ek\">---&gt;</span> ");
            i += 5;
        }

        // The type is the run before the first ": ", and only when it looks like one: a message can hold a
        // colon of its own, but a type name has no spaces in it.
        var colon = s.IndexOf(": ", i, to - i, StringComparison.Ordinal);

        if (colon < 0 || s.LastIndexOf(' ', colon, colon - i) >= i)
        {
            AppendEscaped(sb, s, i, to - i);
            return;
        }

        AppendExceptionTypeName(sb, s, i, colon);
        AppendEscaped(sb, s, colon, to - colon);
    }

    /// <summary>The exception's own type: namespace muted, the type name itself in the error colour.</summary>
    private static void AppendExceptionTypeName(StringBuilder sb, string s, int from, int to)
    {
        var dot = s.LastIndexOf('.', to - 1, to - from);

        if (dot > from)
        {
            sb.Append("<span class=\"eq\">");
            AppendEscaped(sb, s, from, dot + 1 - from);
            sb.Append("</span>");
            from = dot + 1;
        }

        sb.Append("<span class=\"ex\">");
        AppendEscaped(sb, s, from, to - from);
        sb.Append("</span>");
    }

    /// <summary>
    /// The ')' matching the '(' at <paramref name="open"/>, or <paramref name="to"/> when the line is cut
    /// short — a truncated capture still renders.
    /// </summary>
    private static int FindMatchingParen(string s, int open, int to)
    {
        var depth = 0;

        for (var i = open; i < to; i++)
        {
            if (s[i] == '(')
                depth++;
            else if (s[i] == ')' && --depth == 0)
                return i;
        }

        return to;
    }

    #endregion Stack trace

    #region cURL

    /// <summary>
    /// The cURL block is one very long line. Highlighting just the command, its flags and its quoted
    /// arguments is enough to find the header you are looking for without reading the whole thing.
    /// </summary>
    internal static string Curl(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        if (text.Length > MaxColorizeChars)
            return Escape(text);

        var sb = new StringBuilder(text.Length + (text.Length / 3));
        var i = 0;
        var plainStart = 0;

        var lead = 0;
        while (lead < text.Length && char.IsWhiteSpace(text[lead]))
            lead++;

        if (lead + 4 <= text.Length && string.CompareOrdinal(text, lead, "curl", 0, 4) == 0)
        {
            AppendEscaped(sb, text, 0, lead);
            sb.Append("<span class=\"cc\">curl</span>");
            i = plainStart = lead + 4;
        }

        while (i < text.Length)
        {
            var c = text[i];

            if (c == '"')
            {
                FlushPlain(sb, text, plainStart, i);
                var end = ScanQuoted(text, i);
                AppendCurlArgument(sb, text, i, end);
                i = plainStart = end;
                continue;
            }

            if (c == '-' && (i == 0 || char.IsWhiteSpace(text[i - 1])))
            {
                FlushPlain(sb, text, plainStart, i);
                var end = i;
                while (end < text.Length && !char.IsWhiteSpace(text[end]))
                    end++;
                sb.Append("<span class=\"cf\">");
                AppendEscaped(sb, text, i, end - i);
                sb.Append("</span>");
                i = plainStart = end;
                continue;
            }

            i++;
        }

        FlushPlain(sb, text, plainStart, text.Length);
        return sb.ToString();
    }

    /// <summary>
    /// A quoted cURL argument. When it is a URL carrying a query string, that query gets the same
    /// separator colouring as a form body — the target URL is usually the one argument you are reading.
    /// </summary>
    private static void AppendCurlArgument(StringBuilder sb, string s, int start, int end)
    {
        var closed = end > start + 1 && s[end - 1] == '"';
        var inner = s[(start + 1)..(closed ? end - 1 : end)];

        var question = inner.IndexOf('?');

        if (question < 0 || inner.IndexOf('=', question) < 0)
        {
            sb.Append("<span class=\"cs\">");
            AppendEscaped(sb, s, start, end - start);
            sb.Append("</span>");
            return;
        }

        sb.Append("<span class=\"cs\">&quot;");
        AppendEscaped(sb, inner, 0, question);
        sb.Append("<span class=\"qs\">?</span>");
        AppendQuery(sb, inner[(question + 1)..]);

        if (closed)
            sb.Append("&quot;");

        sb.Append("</span>");
    }

    private static int ScanQuoted(string s, int openingQuote)
    {
        var i = openingQuote + 1;
        while (i < s.Length)
        {
            if (s[i] == '\\')
            {
                i += 2;
                continue;
            }

            if (s[i] == '"')
                return i + 1;

            i++;
        }

        return s.Length;
    }

    #endregion cURL

    private static void FlushPlain(StringBuilder sb, string s, int from, int to)
    {
        if (to > from)
            AppendEscaped(sb, s, from, to - from);
    }

    private static bool StartsWith(string s, int at, string value) =>
        at + value.Length <= s.Length && string.CompareOrdinal(s, at, value, 0, value.Length) == 0;
}
