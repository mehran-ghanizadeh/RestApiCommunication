using static RestApiCommunication.LogViewer.LogHtmlText;

namespace RestApiCommunication.LogViewer;

/// <summary>
/// Renders a JSON or XML body as a beautified, per-node collapsible tree.
/// </summary>
/// <remarks>
/// Captured bodies arrive minified — a whole availability response on one line. This re-emits them
/// indented, one token group per line, with every container wrapped in a
/// <c>&lt;details&gt;</c> so it can be folded away. Still no script: the fold is native HTML, and the
/// collapsed-state placeholder (<c>{…3}</c> / <c>&lt;/tag&gt;</c>) is swapped in by a CSS rule keyed on
/// the <c>[open]</c> attribute.
/// <para>
/// Indentation is emitted as <b>literal spaces</b>, not CSS padding, for two reasons: it survives
/// <c>innerText</c> (so the copy button yields properly indented text) and it keeps a wrapped long
/// value visually inside its own level.
/// </para>
/// <para>
/// <b>Unlike the flat colorizer, this one is strict — deliberately.</b> A tree has to agree with
/// itself: an unbalanced brace or a mismatched close tag would produce nesting that lies about the
/// payload's shape. So anything less than cleanly-structured input makes the emitter return false and
/// hand the body back to <see cref="LogBodyColorizer"/>, whose scanner colours what it can
/// and never rejects anything. Truncated captures therefore still render — just flat.
/// </para>
/// </remarks>
internal static class LogBodyTree
{
    /// <summary>
    /// Bodies larger than this are colorized flat instead. A tree costs one <c>&lt;details&gt;</c> plus
    /// three elements per container, so the DOM grows far faster than the text does.
    /// </summary>
    /// <remarks>
    /// Raised from 131,072 deliberately: at the old value a routine flight-search response — 3.2 MB and
    /// 62,743 nodes is an ordinary one, not an outlier — fell past this guard, then past
    /// <see cref="LogBodyColorizer.MaxColorizeChars"/>, and landed as undifferentiated plain
    /// text. Reading those is the reason the viewer exists, so the budget now covers them.
    /// <para>
    /// What keeps the cost bounded is <see cref="MaxOpenDepth"/>, not this: past depth 4 every node is
    /// emitted inside a collapsed <c>&lt;details&gt;</c>, and a browser does not lay out what it does
    /// not show. The elements are parsed once; only the opened spine is measured.
    /// </para>
    /// </remarks>
    internal const int MaxTreeChars = 4_000_000;

    /// <summary>Belt to <see cref="MaxTreeChars"/>' braces: a small but pathologically nested body.</summary>
    private const int MaxNodes = 100_000;

    /// <summary>Nodes at or past this depth start collapsed, so a deep payload opens to a readable shape.</summary>
    private const int MaxOpenDepth = 4;

    private const int MaxDepth = 64;

    /// <summary>Two literal spaces per level.</summary>
    private const int IndentWidth = 2;

    /// <summary>
    /// Notice appended when the tree was built from a repaired payload, so nobody mistakes the added
    /// brackets for something the remote service actually sent. It names the count because "some brackets
    /// were added" invites the question this is meant to answer.
    /// </summary>
    private static string TruncatedNotice(int brackets) =>
        "<div class=\"nl tr\">… response is cut off here — " + brackets +
        (brackets == 1 ? " closing bracket" : " closing brackets") +
        " added for display, not sent by the remote service</div>";

    internal static bool TryRenderJson(string body, out string html)
    {
        html = null;

        if (string.IsNullOrEmpty(body) || body.Length > MaxTreeChars)
            return false;

        if (TryEmitJson(body, null, out html))
            return true;

        // A capture cut off mid-payload is the ordinary failure here, not an exotic one — a gateway
        // timeout or a killed connection produces one every time. Close what the writer never got to
        // close, render that, and label it.
        return TryRepairJson(body, out var repaired, out var brackets)
            && TryEmitJson(repaired, TruncatedNotice(brackets), out html);
    }

    private static bool TryEmitJson(string body, string notice, out string html)
    {
        html = null;

        var output = new StringBuilder(body.Length * 3);

        if (!new JsonEmitter(body, output).Run())
            return false;

        if (notice is not null)
            output.Append(notice);

        html = output.ToString();
        return true;
    }

    /// <summary>
    /// Completes a payload that simply stops: closes an open string, drops a dangling comma or supplies
    /// the missing value after a dangling <c>"key":</c>, then closes every container still open. False
    /// when nothing was missing (the strict pass failed for another reason) or when there are more
    /// closers than openers, which is damage rather than truncation.
    /// </summary>
    private static bool TryRepairJson(string body, out string repaired, out int brackets)
    {
        repaired = null;
        brackets = 0;

        var open = new List<char>(16);
        var inString = false;
        var escaped = false;

        foreach (var c in body)
        {
            if (inString)
            {
                if (escaped)
                    escaped = false;
                else if (c == '\\')
                    escaped = true;
                else if (c == '"')
                    inString = false;

                continue;
            }

            switch (c)
            {
                case '"':
                    inString = true;
                    break;
                case '{' or '[':
                    open.Add(c);
                    break;
                case '}' or ']':
                    if (open.Count == 0)
                        return false;
                    open.RemoveAt(open.Count - 1);
                    break;
            }
        }

        if (!inString && open.Count == 0)
            return false;

        var sb = new StringBuilder(body.Length + open.Count + 8);
        sb.Append(body.TrimEnd());

        // Close the string first, so the dangling-value check below sees the real last token.
        if (inString)
            sb.Append('"');

        var last = LastNonWhitespace(sb);
        if (last == ':')
            sb.Append("null");
        else if (last == ',')
            sb.Length--;

        for (var i = open.Count - 1; i >= 0; i--)
            sb.Append(open[i] == '{' ? '}' : ']');

        brackets = open.Count;
        repaired = sb.ToString();
        return true;
    }

    private static char LastNonWhitespace(StringBuilder sb)
    {
        for (var i = sb.Length - 1; i >= 0; i--)
            if (!char.IsWhiteSpace(sb[i]))
                return sb[i];

        return '\0';
    }

    internal static bool TryRenderXml(string body, out string html)
    {
        html = null;

        if (string.IsNullOrEmpty(body) || body.Length > MaxTreeChars)
            return false;

        var output = new StringBuilder(body.Length * 3);

        if (!new XmlEmitter(body, output).Run())
            return false;

        html = output.ToString();
        return true;
    }

    #region Shared emission

    private static void AppendIndent(StringBuilder output, int depth) =>
        output.Append(' ', depth * IndentWidth);

    /// <summary>
    /// Opens a node and emits its indent followed by the toggle widget, so the [+]/[-] sits <b>at the
    /// node's own indentation</b> rather than in a gutter at the far left. It is a real element, not a
    /// <c>::before</c>, precisely because generated content cannot be placed after the indent text.
    /// </summary>
    private static void OpenNode(StringBuilder output, int depth)
    {
        output.Append("<details class=\"nd\"").Append(depth < MaxOpenDepth ? " open" : null).Append("><summary>");
        AppendIndent(output, depth);
        output.Append("<span class=\"tw\"></span>");
    }

    private static void OpenChildren(StringBuilder output) => output.Append("</summary><div class=\"ni\">");

    private static void OpenCloseLine(StringBuilder output, int depth)
    {
        output.Append("</div><div class=\"nl\">");
        AppendIndent(output, depth);
    }

    private static void CloseNode(StringBuilder output) => output.Append("</div></details>");

    private static void OpenLine(StringBuilder output, int depth)
    {
        output.Append("<div class=\"nl\">");
        AppendIndent(output, depth);
    }

    private static void CloseLine(StringBuilder output) => output.Append("</div>");

    #endregion Shared emission

    #region JSON

    private sealed class JsonEmitter(string source, StringBuilder output)
    {
        private int _at;
        private int _nodes;

        internal bool Run()
        {
            SkipWhitespace();

            if (_at >= source.Length)
                return false;

            if (!EmitValue(0, null, comma: false))
                return false;

            SkipWhitespace();

            // Trailing content means this was not one clean document — let the flat path have it.
            return _at == source.Length;
        }

        private void SkipWhitespace()
        {
            while (_at < source.Length && char.IsWhiteSpace(source[_at]))
                _at++;
        }

        private bool EmitValue(int depth, string labelHtml, bool comma)
        {
            if (depth > MaxDepth || ++_nodes > MaxNodes || _at >= source.Length)
                return false;

            return source[_at] switch
            {
                '{' => EmitContainer(depth, labelHtml, comma, '{', '}'),
                '[' => EmitContainer(depth, labelHtml, comma, '[', ']'),
                _ => EmitScalar(depth, labelHtml, comma)
            };
        }

        private bool EmitContainer(int depth, string labelHtml, bool comma, char open, char close)
        {
            var count = CountMembers(_at);
            if (count < 0)
                return false;

            _at++; // past the opening brace
            SkipWhitespace();

            if (count == 0)
            {
                // "{}" / "[]" is a value, not a structure — no point giving it a fold.
                if (_at >= source.Length || source[_at] != close)
                    return false;

                _at++;
                OpenLine(output, depth);
                AppendLabel(labelHtml);
                Punct($"{open}{close}");
                AppendComma(comma);
                CloseLine(output);
                return true;
            }

            OpenNode(output, depth);
            AppendLabel(labelHtml);
            Punct(open);

            // Shown only while collapsed (a CSS rule hides it when [open]), so a folded node still
            // says what it is holding.
            output.Append("<span class=\"cl\"><span class=\"mu\">…").Append(count).Append("</span>");
            Punct(close);
            AppendComma(comma);
            output.Append("</span>");

            OpenChildren(output);

            for (var n = 0; n < count; n++)
            {
                SkipWhitespace();

                string memberLabel = null;
                if (open == '{')
                {
                    if (_at >= source.Length || source[_at] != '"')
                        return false;

                    var keyEnd = LogBodyColorizer.ScanJsonString(source, _at);
                    if (keyEnd < 0)
                        return false;

                    memberLabel = Token("jk", _at, keyEnd - _at) + "<span class=\"jp\">:</span> ";
                    _at = keyEnd;

                    SkipWhitespace();
                    if (_at >= source.Length || source[_at] != ':')
                        return false;

                    _at++;
                    SkipWhitespace();
                }

                if (!EmitValue(depth + 1, memberLabel, comma: n < count - 1))
                    return false;

                SkipWhitespace();

                if (n >= count - 1)
                    continue;

                if (_at >= source.Length || source[_at] != ',')
                    return false;

                _at++;
            }

            SkipWhitespace();
            if (_at >= source.Length || source[_at] != close)
                return false;

            _at++;

            OpenCloseLine(output, depth);
            Punct(close);
            AppendComma(comma);
            CloseNode(output);
            return true;
        }

        private bool EmitScalar(int depth, string labelHtml, bool comma)
        {
            var start = _at;
            string cssClass;

            if (source[_at] == '"')
            {
                var end = LogBodyColorizer.ScanJsonString(source, _at);
                if (end < 0)
                    return false;

                _at = end;
                cssClass = "js";
            }
            else if (source[_at] is '-' or '+' || char.IsAsciiDigit(source[_at]))
            {
                while (_at < source.Length &&
                       (source[_at] is '-' or '+' or '.' or 'e' or 'E' || char.IsAsciiDigit(source[_at])))
                    _at++;

                cssClass = "jn";
            }
            else
            {
                var length = LogBodyColorizer.MatchJsonLiteral(source, _at);
                if (length == 0)
                    return false;

                _at += length;
                cssClass = "jl";
            }

            OpenLine(output, depth);
            AppendLabel(labelHtml);
            output.Append(Token(cssClass, start, _at - start));
            AppendComma(comma);
            CloseLine(output);
            return true;
        }

        /// <summary>
        /// Direct members of the container opening at <paramref name="openAt"/>, or -1 if it never closes.
        /// Counting up front is what lets the collapsed placeholder carry a number without buffering
        /// the children into a second builder.
        /// </summary>
        private int CountMembers(int openAt)
        {
            var depth = 0;
            var separators = 0;
            var sawContent = false;

            for (var i = openAt; i < source.Length; i++)
            {
                var c = source[i];

                if (c == '"')
                {
                    var end = LogBodyColorizer.ScanJsonString(source, i);
                    if (end < 0)
                        return -1;

                    if (depth == 1)
                        sawContent = true;

                    i = end - 1;
                    continue;
                }

                if (c is '{' or '[')
                {
                    depth++;
                    if (depth == 2)
                        sawContent = true;
                    continue;
                }

                if (c is '}' or ']')
                {
                    depth--;
                    if (depth == 0)
                        return sawContent ? separators + 1 : 0;
                    continue;
                }

                if (depth != 1)
                    continue;

                if (c == ',')
                    separators++;
                else if (c != ':' && !char.IsWhiteSpace(c))
                    sawContent = true;
            }

            return -1;
        }

        private string Token(string cssClass, int start, int length)
        {
            var sb = new StringBuilder(length + 24);
            sb.Append("<span class=\"").Append(cssClass).Append("\">");
            AppendEscaped(sb, source, start, length);
            sb.Append("</span>");
            return sb.ToString();
        }

        private void AppendLabel(string labelHtml)
        {
            if (labelHtml is not null)
                output.Append(labelHtml);
        }

        private void Punct(char c) => output.Append("<span class=\"jp\">").Append(c).Append("</span>");

        private void Punct(string s) => output.Append("<span class=\"jp\">").Append(s).Append("</span>");

        private void AppendComma(bool comma)
        {
            if (comma)
                Punct(',');
        }
    }

    #endregion JSON

    #region XML

    private sealed class XmlEmitter(string source, StringBuilder output)
    {
        private int _at;
        private int _nodes;

        internal bool Run()
        {
            SkipWhitespace();

            if (_at >= source.Length || source[_at] != '<')
                return false;

            while (true)
            {
                SkipWhitespace();

                if (_at >= source.Length)
                    return true;

                // Text outside any element is not something a tree can place.
                if (source[_at] != '<')
                    return false;

                if (!EmitNode(0))
                    return false;
            }
        }

        private void SkipWhitespace()
        {
            while (_at < source.Length && char.IsWhiteSpace(source[_at]))
                _at++;
        }

        private bool EmitNode(int depth)
        {
            if (depth > MaxDepth || ++_nodes > MaxNodes)
                return false;

            if (_at >= source.Length || source[_at] != '<')
                return false;

            if (StartsWith("<!--"))
                return EmitDelimited(depth, "-->", "xc");
            if (StartsWith("<![CDATA["))
                return EmitDelimited(depth, "]]>", "xc");
            if (StartsWith("<?"))
                return EmitDelimited(depth, "?>", "xp");
            if (StartsWith("<!"))
                return EmitDelimited(depth, ">", "xp");

            // A close tag here means the document is unbalanced.
            if (_at + 1 < source.Length && source[_at + 1] == '/')
                return false;

            return EmitElement(depth);
        }

        private bool EmitElement(int depth)
        {
            var tagStart = _at;
            var tagEnd = FindTagEnd(tagStart);
            if (tagEnd < 0)
                return false;

            var name = ReadName(tagStart + 1, tagEnd);
            if (name.Length == 0)
                return false;

            // "<hr>" and friends never close. Without this an nginx 504 page — one of the commonest
            // non-JSON bodies in these captures — mismatched at "</body>" and lost its tree entirely.
            //
            // But the name alone does not decide it: a void-list word is only *actually* void when
            // nothing closes it. HTML writes "<hr>" with no "</hr>"; XML payloads use the same words as
            // ordinary containers — one NDC API's "<Link>…</Link>", another remote service's "<source>…</source>".
            // Guessing from the list alone is wrong in both directions and expensive when it is: this
            // emitter is strict, so one mismatched close drops the WHOLE body to the flat colorizer.
            // Asking whether a close tag exists costs one scan and settles it for any vocabulary.
            var selfClosing = source[tagEnd - 1] == '/' || (IsVoidElement(name) && !HasCloseTag(name, tagEnd + 1));
            _at = tagEnd + 1;

            if (selfClosing)
            {
                OpenLine(output, depth);
                LogBodyColorizer.AppendTag(output, source, tagStart);
                CloseLine(output);
                return true;
            }

            var nextTag = source.IndexOf('<', _at);
            if (nextTag < 0)
                return false;

            // Text-only content stays on one line: <Date>2026-08-01</Date> reads better unfolded.
            if (nextTag + 1 < source.Length && source[nextTag + 1] == '/')
            {
                var closeEnd = FindTagEnd(nextTag);
                if (closeEnd < 0 || !string.Equals(ReadName(nextTag + 2, closeEnd), name, StringComparison.Ordinal))
                    return false;

                var text = source[_at..nextTag];

                OpenLine(output, depth);
                LogBodyColorizer.AppendTag(output, source, tagStart);
                if (text.Trim().Length > 0)
                    AppendEscaped(output, text.Trim());
                LogBodyColorizer.AppendTag(output, source, nextTag);
                CloseLine(output);

                _at = closeEnd + 1;
                return true;
            }

            OpenNode(output, depth);
            LogBodyColorizer.AppendTag(output, source, tagStart);

            output.Append("<span class=\"cl\"><span class=\"mu\">…</span><span class=\"xp\">&lt;/</span><span class=\"xt\">");
            AppendEscaped(output, name);
            output.Append("</span><span class=\"xp\">&gt;</span></span>");

            OpenChildren(output);

            while (true)
            {
                var lt = source.IndexOf('<', _at);
                if (lt < 0)
                    return false;

                if (lt > _at)
                {
                    // Mixed content: the text between two child elements is a line of its own.
                    var text = source[_at..lt].Trim();
                    if (text.Length > 0)
                    {
                        OpenLine(output, depth + 1);
                        AppendEscaped(output, text);
                        CloseLine(output);
                    }
                }

                _at = lt;

                if (_at + 1 < source.Length && source[_at + 1] == '/')
                {
                    var closeEnd = FindTagEnd(_at);
                    if (closeEnd < 0 || !string.Equals(ReadName(_at + 2, closeEnd), name, StringComparison.Ordinal))
                        return false;

                    OpenCloseLine(output, depth);
                    LogBodyColorizer.AppendTag(output, source, _at);
                    CloseNode(output);

                    _at = closeEnd + 1;
                    return true;
                }

                if (!EmitNode(depth + 1))
                    return false;
            }
        }

        private bool EmitDelimited(int depth, string closing, string cssClass)
        {
            var at = source.IndexOf(closing, _at, StringComparison.Ordinal);
            if (at < 0)
                return false;

            var end = at + closing.Length;

            OpenLine(output, depth);
            output.Append("<span class=\"").Append(cssClass).Append("\">");
            AppendEscaped(output, source, _at, end - _at);
            output.Append("</span>");
            CloseLine(output);

            _at = end;
            return true;
        }

        /// <summary>Index of the '&gt;' closing the tag at <paramref name="at"/>, ignoring quoted values; -1 if none.</summary>
        private int FindTagEnd(int at)
        {
            var quote = '\0';

            for (var i = at + 1; i < source.Length; i++)
            {
                var c = source[i];

                if (quote != '\0')
                {
                    if (c == quote)
                        quote = '\0';
                    continue;
                }

                if (c is '"' or '\'')
                    quote = c;
                else if (c == '>')
                    return i;
                else if (c == '<')
                    return -1;
            }

            return -1;
        }

        private string ReadName(int from, int tagEnd)
        {
            var i = from;
            while (i < tagEnd && !char.IsWhiteSpace(source[i]) && source[i] != '/')
                i++;

            return i > from ? source[from..i] : string.Empty;
        }

        private bool StartsWith(string value) =>
            _at + value.Length <= source.Length && string.CompareOrdinal(source, _at, value, 0, value.Length) == 0;

        /// <summary>
        /// HTML elements that never take a closing tag. Remote service responses are often an HTML error page
        /// from something in front of the API rather than the API itself, so the tree has to tolerate
        /// them.
        /// </summary>
        /// <remarks>
        /// <b>Membership here is a candidacy, not a verdict</b> — <see cref="HasCloseTag"/> decides.
        /// These are ordinary English words and XML vocabularies use them as containers: one NDC API
        /// sends <c>&lt;Link&gt;…&lt;/Link&gt;</c> in every shopping response, another remote service an unprefixed
        /// <c>&lt;source&gt;S&lt;/source&gt;</c> in every PNR reply. <c>source</c> was previously removed
        /// from this list to work around the second case, which fixed one remote service and left the rest;
        /// with the close-tag check it belongs here again and the list is HTML's, complete.
        /// </remarks>
        private static bool IsVoidElement(string name) => VoidElements.Contains(name);

        /// <summary>
        /// Whether a closing tag for <paramref name="name"/> appears after <paramref name="from"/> —
        /// the difference between HTML's void <c>&lt;br&gt;</c> and an XML container that happens to
        /// share its name.
        /// </summary>
        /// <remarks>
        /// The character after the name must be <c>&gt;</c> or whitespace, so <c>&lt;/Link&gt;</c>
        /// answers for <c>Link</c> but <c>&lt;/Linkage&gt;</c> does not. A false positive here is not a
        /// silent wrong answer: the emitter would fail to match and decline the body, which is exactly
        /// what it does today for every one of these names.
        /// </remarks>
        private bool HasCloseTag(string name, int from)
        {
            for (var at = from; (at = source.IndexOf("</", at, StringComparison.Ordinal)) >= 0; at += 2)
            {
                var nameAt = at + 2;
                if (nameAt + name.Length > source.Length)
                    return false;

                if (string.Compare(source, nameAt, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) != 0)
                    continue;

                var after = nameAt + name.Length;
                if (after >= source.Length)
                    return false;

                if (source[after] == '>' || char.IsWhiteSpace(source[after]))
                    return true;
            }

            return false;
        }

        private static readonly HashSet<string> VoidElements = new(StringComparer.OrdinalIgnoreCase)
        {
            "area", "base", "br", "col", "embed", "hr", "img",
            "input", "link", "meta", "param", "source", "track", "wbr"
        };
    }

    #endregion XML
}
