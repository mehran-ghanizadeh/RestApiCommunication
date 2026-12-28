using System.Globalization;
using System.IO.Compression;


using RestApiCommunication.Utilities;

using static RestApiCommunication.LogViewer.LogHtmlText;

namespace RestApiCommunication.LogViewer;

/// <summary>
/// Renders a remote service / public-API capture as a single self-contained HTML document — colorized,
/// monospaced, no external CSS or JS.
/// </summary>
/// <remarks>
/// The grammar this reads is the one three writers emit: <see cref="RestApiRequestExtensions"/> and
/// <see cref="RestApiResponseExtensions"/> in this project produce the Request and Response blocks,
/// <c>CustomMessageInspector.FileHeader</c> the file header, and <c>PublicApiLoggingMiddleware</c>
/// deliberately mirrors the same skeleton. Keeping the reader in the same project as the delimiter
/// constants it depends on is the point — a change to one surfaces the other.
/// <para>
/// <b>Nothing is dropped and nothing throws.</b> A line the walk does not recognize is emitted
/// escaped and verbatim, so a writer growing a new section degrades to "renders unstyled" rather
/// than "renders wrong". Two things are deliberately not byte-faithful: the <c>====</c> decoration
/// lines become hairlines and the body delimiter characters become a panel border. <c>?raw=1</c>
/// on the middleware remains the source of truth.
/// </para>
/// <para>
/// Collapse/expand is <c>&lt;details&gt;</c>/<c>&lt;summary&gt;</c> — native HTML, no script.
/// </para>
/// </remarks>
public static partial class LogHtmlRenderer
{
    private const string RequestBanner = "##################### Request #####################";
    private const string ResponseBanner = "##################### Response #####################";
    private const string FileHeaderPrefix = "########";
    private const string ActionMarker = "Action: [";
    private const string Finished = "🔚";

    /// <summary>What the writers put between the file header's fields.</summary>
    private const string FieldSeparator = "####";

    // The words the LEGACY reply marker is built from — "#### Replay Time: <stamp>" followed by
    // "#### Replay:". Spelled the way the writers spell it: CustomMessageInspector has emitted "Replay"
    // for "Reply" for years, in three near-variants differing only in spacing ("#### Replay Time:",
    // "#### Replay Time :", "####Replay :"), so LegacyReplyMarker matches these WORDS and not the exact
    // strings. The corrected spelling is taken too, so a writer fixed later does not lose its block.
    //
    // Named for the same reason the section labels below are: a typo in one fails SILENTLY — the reply
    // simply keeps rendering inside the Request block it follows, which is the defect this exists to fix.
    private const string LegacyReplyPrefix = "####";
    private const string LegacyReplyWord = "Replay";
    private const string LegacyReplyWordFixed = "Reply";
    private const string LegacyReplyTimeWord = "Time";

    /// <summary>
    /// How <c>CustomMessageInspector.DateTimeFormat</c> writes the two timestamps a transaction is
    /// measured between. Parsed with <see cref="CultureInfo.InvariantCulture"/> because the writer
    /// formats it from a fixed pattern, not from the host's culture.
    /// </summary>
    private const string TimestampFormat = "yyyy-MM-dd HH:mm:ss.fff";

    /// <summary>
    /// U+28FF, the full braille cell — two dots wide by four high, and already this repo's house glyph.
    /// Written as an escape rather than a literal so the source cannot be broken by a re-encode.
    /// </summary>
    private const string Separator = "\u28FF";

    private const char RequestBodyOpen = '⸨';
    private const char RequestBodyClose = '⸩';
    private const char ResponseBodyOpen = '⟦';
    private const char ResponseBodyClose = '⟧';
    private const char CurlOpen = '❮';
    private const char CurlClose = '❯';

    // Every section label the walk matches on. Named because a typo in any of them fails SILENTLY —
    // the line simply never matches and the section renders unstyled — and because each is load-bearing
    // in more than one decision: which panel folds, which Section a line belongs to, whether the
    // capture carries an embedded cURL block, and where the URL, headers and request body start.
    private const string UrlLabel = "Url:";
    private const string HeadersLabel = "Headers:";
    private const string BodyLabel = "Body:";
    private const string CurlLabel = "cURL:";

    // The two stamps a transaction is measured between. "Reply Time:", not "Response Time:" — that is
    // what RestApiResponseExtensions writes. Named because three callers now depend on the spelling: the
    // Time section, the duration pair, and the label synthesized over a lifted legacy reply stamp.
    private const string TimeLabelRequest = "Request Time:";
    private const string TimeLabelReply = "Reply Time:";

    /// <summary>
    /// What <c>RestApiClient</c>'s catch puts in front of a logged exception — <c>$"Exception :: {ex}"</c>.
    /// A reply opening with it is not a payload the remote service sent, so the panel is labelled
    /// <see cref="ExceptionLabel"/> and the prefix comes off: the label says what the prefix said, and
    /// what is left is the exception itself, which is what you want to copy.
    /// </summary>
    private const string ExceptionPrefix = "Exception :: ";
    private const string ExceptionLabel = "Exception:";

    /// <summary>
    /// The marker a failed call's Response block carries, deliberately NOT the 5xx <c>⛔</c>: a 5xx is a
    /// status the remote service sent, this is a call that never got one, and a reader should be able to tell
    /// them apart at a glance even though both take the same border colour.
    /// </summary>
    /// <remarks>
    /// Tripled on purpose. Every other marker on the page is one glyph, so a run of three reads as louder
    /// than any of them at a glance — which is the point on the one block that means the call did not
    /// happen at all. Spaced rather than run together so the three stay countable at 14px instead of
    /// blurring into one wide mark.
    /// </remarks>
    private const string ExceptionMarker = "❌ ❌ ❌";

    /// <summary>How much of the text the sniff test reads. The header and the first banner are well inside this.</summary>
    private const int SniffLength = 8192;

    /// <summary>
    /// A pre-check before compressing, not the budget: above this the capture is not embedded at all.
    /// Set to the middleware's own <c>MaxContentBytes</c> ceiling, so anything it was willing to render
    /// is worth trying to carry. <see cref="MaxEmbedEncodedChars"/> is what actually decides.
    /// </summary>
    private const int MaxEmbedRawChars = 8_000_000;

    /// <summary>
    /// The page-weight budget for the embedded log, applied to the base64 that actually ships rather
    /// than to the text behind it — which is the only place it costs anything. Captures compress to
    /// roughly a tenth of their base64-only size, so this is reached only by a payload that does not
    /// compress, and dropping the embed is the right answer for one of those anyway. The "as raw"
    /// toolbar buttons are omitted with it.
    /// </summary>
    private const int MaxEmbedEncodedChars = 2_000_000;

    // GeneratedRegex, not RegexOptions.Compiled: the matcher is emitted at compile time instead of
    // being IL-emitted on first use, which is what the rest of the library already does
    // (RestApiSoapFaultException, RestApiHttpMessageExtensions). Patterns are unchanged.
    [GeneratedRegex(@"^HTTPS?/[\d.]+\s+(\d{3})\b", RegexOptions.CultureInvariant)]
    private static partial Regex StatusLinePattern();

    [GeneratedRegex(@"^\[(?<method>[A-Za-z]+)\]\s+(?<rest>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex UrlLinePattern();

    private enum Section { None, Headers, Url, Time, Body, Curl, Other }

    /// <summary>
    /// Which half of a legacy reply a line is: the <c>Stamp</c> line that carries the reply time inline,
    /// or the <c>Payload</c> marker that opens the body under it. The two are told apart because a reply
    /// is TWO lines and only the first of them starts a NEW one — see <see cref="FindBlockEnd"/>.
    /// </summary>
    private enum LegacyReply { No, Stamp, Payload }

    /// <summary>
    /// Whether <paramref name="text"/> looks like one of these captures. Cheap enough to run on every
    /// candidate response: it reads a fixed prefix, never the whole body.
    /// </summary>
    public static bool IsLogCapture(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var head = text.Length > SniffLength ? text[..SniffLength] : text;

        if (head.Contains(RequestBanner, StringComparison.Ordinal) ||
            head.Contains(ResponseBanner, StringComparison.Ordinal))
            return true;

        // A capture whose first transaction is past the sniff window still opens with the file
        // header. Pair it with the 70-'=' underline that always follows, so an unrelated text file
        // that happens to start with hashes is not mistaken for a log.
        var start = 0;
        while (start < head.Length && char.IsWhiteSpace(head[start]))
            start++;

        return start + FileHeaderPrefix.Length <= head.Length
            && string.CompareOrdinal(head, start, FileHeaderPrefix, 0, FileHeaderPrefix.Length) == 0
            && head.Contains("======================", StringComparison.Ordinal);
    }

    /// <summary>Renders the complete HTML document. Never returns null.</summary>
    /// <param name="logText">The raw capture.</param>
    /// <param name="title">
    /// Page title; <see cref="DeriveTitle"/> names the capture from its file header when this is
    /// omitted. Either way it is shown between the <c>"Log ⣿ "</c> marker and the capture's opening
    /// action — see <see cref="PageTitle"/>.
    /// </param>
    public static string Render(string logText, string title = null)
    {
        logText ??= string.Empty;

        var lines = SplitLines(logText);
        var sb = new StringBuilder(logText.Length + LogHtmlStyles.Css.Length + 4096);

        // Read once and used twice, in two forms: the remote service's own wording in the title, the
        // filename-safe reduction in the download stem.
        var openingAction = OpeningAction(lines);

        sb.Append("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\">")
          .Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
          .Append("<link rel=\"icon\" href=\"").Append(LogHtmlIcons.Favicon).Append("\"><title>");
        AppendEscaped(sb, PageTitle(
            string.IsNullOrWhiteSpace(title) ? DeriveTitle(lines) : title.Trim(),
            openingAction));
        sb.Append("</title><style>").Append(LogHtmlStyles.Css).Append("</style>")
          // In <head> so a stored theme is applied before the first paint, not after it.
          .Append("<script>").Append(LogHtmlScript.HeadJs).Append("</script>")
          .Append("</head><body><div class=\"doc\"");

        // The untouched log travels with the page so "copy/save as raw" work offline, on a file://
        // copy, and without a second request. Base64 carries no HTML-special characters, so it needs
        // no escaping and cannot break out of the attribute; the gzip under it is what makes carrying
        // the log cost a tenth of the text rather than a third more than it.
        var encodedRaw = EncodeRaw(logText);
        if (encodedRaw is not null)
            sb.Append(" data-rawz=\"").Append(encodedRaw).Append('"');

        sb.Append('>');

        var baseName = FileBaseName(lines);

        // The whole-file download carries the opening action too, so a folder of saved captures sorts
        // by remote service and then by what the call actually did. The per-block names below pick their
        // action up as the walk passes each banner, which is why only this one has to look ahead.
        AppendToolbar(sb, Join(baseName, Sanitize(openingAction)), includeRaw: encodedRaw is not null);

        // Whether the cURL repro is embedded is a property of the WRITER, so it is decided once for the
        // whole document rather than per block. A capture written before the cURL move carries the
        // block; one written after does not and has it synthesized. Deciding per block would give a
        // mixed capture — an old one whose second transaction happened to omit the section — a
        // synthesized panel beside an embedded one, which is not a shape any writer ever produced.
        RenderContent(sb, lines, baseName, hasEmbeddedCurl: HasCurlSection(lines));

        sb.Append("</div><script>").Append(LogHtmlScript.Js).Append("</script></body></html>");
        return sb.ToString();
    }

    /// <summary>
    /// The capture gzipped and base64'd for <c>data-rawz</c>, or null when it is not worth carrying —
    /// in which case the "as raw" toolbar buttons are not emitted either.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>gzip, not raw deflate.</b> The page decodes this with <c>DecompressionStream('gzip')</c>,
    /// and the three format names JS accepts map to three different .NET writers:
    /// <c>'gzip'</c> to <see cref="GZipStream"/>, <c>'deflate'</c> to <c>ZLibStream</c>, and
    /// <c>'deflate-raw'</c> to <c>DeflateStream</c>. Raw deflate would save the 18-byte header and
    /// trailer and buy a mismatch that fails at decode time, in the browser, on a developer page.
    /// </para>
    /// <para>
    /// <see cref="CompressionLevel.Optimal"/> rather than <c>SmallestSize</c>: this runs on every
    /// request through the middleware, and on a measured 224 KB capture the two differ by 238 bytes
    /// out of 20 KB.
    /// </para>
    /// </remarks>
    private static string EncodeRaw(string logText)
    {
        if (logText.Length is 0 or > MaxEmbedRawChars)
            return null;

        var bytes = Encoding.UTF8.GetBytes(logText);

        using var compressed = new MemoryStream();

        // Disposed before the stream is read: GZipStream writes its trailer on dispose, so reading
        // Length inside this block would see a truncated member that no decoder accepts.
        using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            gzip.Write(bytes, 0, bytes.Length);

        // Base64 is four characters per three bytes — checked before allocating the string, not after.
        if ((compressed.Length + 2) / 3 * 4 > MaxEmbedEncodedChars)
            return null;

        return Convert.ToBase64String(compressed.GetBuffer(), 0, (int)compressed.Length);
    }

    /// <summary>
    /// The page toolbar: the theme picker, plus the raw-log actions when the log was small enough to
    /// embed. The picker is emitted either way — it does not depend on the raw text being present.
    /// </summary>
    /// <param name="rawName">Download name for "save as raw", without extension.</param>
    private static void AppendToolbar(StringBuilder sb, string rawName, bool includeRaw)
    {
        sb.Append("<div class=\"tb\">");

        // Scoped to .doc rather than to document, so it means "this log" and nothing else on the page.
        // It leads the toolbar because it is the control you reach for first on an unfamiliar capture.
        // "expand" is the opening guess — a capture with a tree always has nodes folded past depth 4 —
        // and the script re-captions it from the actual state before you can click it.
        sb.Append("<button type=\"button\" class=\"tbtn i-expand\" data-act=\"fold\" data-target=\".doc\"")
          .Append(" title=\"Collapse or expand every section in the log\">expand all</button>");

        if (includeRaw)
        {
            // A real anchor, not a button, so ctrl-click and middle-click still work if you do want a new
            // tab — but it navigates in place by default. The href is filled in by the script: "?raw=1"
            // when served (that is the endpoint, and it is shareable), or a blob of the embedded original
            // on a file:// copy where there is no server to ask.
            sb.Append("<a class=\"tbtn i-open\" data-act=\"openraw\" title=\"Open the original log text as plain text\">open as raw</a>")
              .Append("<button type=\"button\" class=\"tbtn i-copy\" data-act=\"copyraw\" title=\"Copy the original log text\">copy as raw</button>")
              .Append("<button type=\"button\" class=\"tbtn i-save\" data-act=\"saveraw\" data-file=\"");
            AppendEscaped(sb, rawName);
            sb.Append("\" title=\"Download the original log text\">save as raw</button>");
        }

        // A display preference, so it sits with the theme and font pickers rather than with the
        // clipboard actions. Captioned by the script from the stored value, like they are.
        sb.Append("<button type=\"button\" class=\"tbtn\" data-act=\"wrap\"")
          .Append(" title=\"Wrap long payload lines, or scroll each panel sideways instead\">wrap: on</button>");

        sb.Append("<select class=\"thm\" id=\"restapi-log-theme\" name=\"theme\" title=\"Colour theme\" aria-label=\"Colour theme\">");

        string openGroup = null;
        foreach (var (value, label, group) in LogHtmlStyles.Themes)
        {
            // <optgroup> is what draws the light/dark separator — no filler <option> needed.
            if (!string.Equals(group, openGroup, StringComparison.Ordinal))
            {
                if (openGroup is not null)
                    sb.Append("</optgroup>");

                if (group is not null)
                {
                    sb.Append("<optgroup label=\"");
                    AppendEscaped(sb, group);
                    sb.Append("\">");
                }

                openGroup = group;
            }

            sb.Append("<option value=\"").Append(value).Append("\">");
            AppendEscaped(sb, label);
            sb.Append("</option>");
        }

        if (openGroup is not null)
            sb.Append("</optgroup>");

        sb.Append("</select>");

        // The stack and href ride on the option itself, so the script needs no lookup table and the
        // <head> restore can re-apply a choice without the list being parsed yet.
        sb.Append("<select class=\"fnt\" id=\"restapi-log-font\" name=\"font\" title=\"Monospace font\" aria-label=\"Monospace font\">");
        foreach (var (value, label, stack, href) in LogHtmlStyles.Fonts)
        {
            sb.Append("<option value=\"").Append(value).Append("\" data-stack=\"");
            AppendEscaped(sb, stack);
            sb.Append("\" data-href=\"");
            AppendEscaped(sb, href);
            sb.Append('"');

            // Marked here rather than left to the script, so the dropdown agrees with the stylesheet's
            // fallback on the very first paint. A stored choice overrides it afterwards.
            if (value == LogHtmlStyles.DefaultFont)
                sb.Append(" selected");

            sb.Append('>');
            AppendEscaped(sb, label);
            sb.Append("</option>");
        }
        sb.Append("</select>");

        sb.Append("</div>");
    }

    /// <summary>
    /// The hover-revealed fold, copy and save trio. <paramref name="target"/> is the class of the element
    /// whose text (or folds) they act on, resolved by the script within the nearest block or panel;
    /// <paramref name="file"/> is the download name, without extension.
    /// </summary>
    private static void AppendActions(StringBuilder sb, string target, string file, string extension)
    {
        sb.Append("<span class=\"acts\">");

        // First, because it changes what the other two would read: copy and save take innerText, so
        // this is the control that decides how much of the payload that is.
        AppendActionButton(sb, "fold", "expand", "i-expand", "Collapse or expand every node in this payload", target, file, null);
        AppendActionButton(sb, "copy", "copy", "i-copy", "Copy", target, file, null);
        AppendActionButton(sb, "save", "save", "i-save", "Save as ." + extension, target, file, extension);
        sb.Append("</span>");
    }

    /// <param name="act">The <c>data-act</c> the script dispatches on.</param>
    /// <param name="caption">
    /// The visible label. Separate from <paramref name="act"/> only for "fold", whose caption is a
    /// <i>state</i> — the script rewrites it to "expand" once the payload is closed.
    /// </param>
    private static void AppendActionButton(StringBuilder sb, string act, string caption, string icon, string tooltip, string target, string file, string extension)
    {
        sb.Append("<button type=\"button\" class=\"cp ").Append(icon)
          .Append("\" data-act=\"").Append(act)
          .Append("\" data-target=\"").Append(target)
          .Append("\" data-file=\"");
        AppendEscaped(sb, file);
        sb.Append('"');

        if (extension is not null)
            sb.Append(" data-ext=\"").Append(extension).Append('"');

        sb.Append(" title=\"").Append(tooltip).Append("\">").Append(caption).Append("</button>");
    }

    #region Document walk

    private static void RenderContent(StringBuilder sb, string[] lines, string baseName, bool hasEmbeddedCurl) =>
        RenderRange(sb, lines, 0, lines.Length, baseName, baseName, hasEmbeddedCurl);

    /// <summary>
    /// Walks <c>[from, to)</c>. Recurses once per action banner, so a transaction's blocks are the
    /// banner's children rather than its siblings and fold away with it.
    /// </summary>
    /// <param name="filePrefix">
    /// Download stem for anything rendered here — <paramref name="baseName"/> at the top level, and
    /// the action's own stem inside a transaction, so a saved payload is named for the call it came from.
    /// </param>
    /// <param name="hasEmbeddedCurl">
    /// Decided ONCE for the whole file by the caller, not per range: it selects the format the capture
    /// was written in. Passing it down rather than re-deciding per transaction is what keeps a
    /// multi-action file from rendering half its blocks each way.
    /// <para>
    /// The justification is not that one writer owns a file — a capture is appended to across a deploy
    /// window, so a file whose early transactions carry an embedded block and whose later ones do not
    /// is possible. It is that a MIXED render is worse than a uniformly wrong one: the file-level
    /// answer gives every block the same treatment, where per-block detection would put a synthesized
    /// panel beside an embedded one and read as a rendering bug. In that window the later blocks lose
    /// the synthesized panel; they still show Url:, Headers: and Body:, so nothing is hidden.
    /// </para>
    /// </param>
    /// <param name="duration">
    /// The enclosing transaction's round trip, handed down so the Response block can show it beside the
    /// stamp it is measured to. Null at the top level and inside a transaction whose two stamps could
    /// not be read — the two halves live in different blocks, so only the caller that spans both knows it.
    /// </param>
    private static void RenderRange(StringBuilder sb, string[] lines, int from, int to, string baseName, string filePrefix, bool hasEmbeddedCurl, string duration = null)
    {
        var i = from;

        // Every capture in this file is "Action: [Book]" eleven times over, so the ordinal is the only
        // thing that tells one pill from the next once they are all collapsed. Counting here is safe
        // because FindActionEnd stops AT the next banner: a recursion never contains another one.
        var actionOrdinal = 0;

        while (i < to)
        {
            var line = lines[i];
            var trimmed = line.Trim();

            if (trimmed.Length == 0)
            {
                AppendBlank(sb);
                i++;
                continue;
            }

            // Order matters: the Request/Response banners also start with '#', so they are matched
            // before the file-header rule that would otherwise swallow them.
            if (trimmed == RequestBanner || trimmed == ResponseBanner)
            {
                i = RenderBlock(sb, lines, i, isRequest: trimmed == RequestBanner, filePrefix, hasEmbeddedCurl, duration);
                continue;
            }

            // A legacy reply gets the same Response block the modern banner does. It is checked here,
            // beside that banner, because it plays the identical role — it is the only other thing in
            // the grammar that opens a reply — and ahead of the file-header rule, which the '#' prefix
            // would otherwise reach first.
            if (LegacyReplyMarker(trimmed, out _) != LegacyReply.No)
            {
                i = RenderBlock(sb, lines, i, isRequest: false, filePrefix, hasEmbeddedCurl, duration, isLegacyReply: true);
                continue;
            }

            if (IsActionBanner(trimmed, out var action))
            {
                // Everything up to the next banner belongs to this call. The writer's banner both closes
                // the previous transaction and opens the next, so "next banner" IS this one's end.
                var end = FindActionEnd(lines, i + 1, to);

                // Three pills in reading order: which call this is, what it did, how long it took. The
                // ordinal leads because it is the one of fixed width — a straight column of #1/#2/#3
                // down the left edge is what you scan when every banner in the capture says the same
                // thing, which here they almost always do. Each stays its own box rather than one long
                // caption, so the row still parses on a collapsed pill.
                sb.Append("<details class=\"ac\" open><summary class=\"as\"><span class=\"an\">#")
                  .Append(++actionOrdinal)
                  .Append("</span><span class=\"ab\">");
                AppendEscaped(sb, action);
                sb.Append("</span>");

                // Digits and a unit, produced here rather than read out of the capture — nothing to
                // escape. Labelled, because "2.82s" alone beside an action name could be read as a
                // timeout setting or an age as easily as an elapsed time.
                var elapsed = ActionDuration(lines, i + 1, end);

                if (elapsed is not null)
                    sb.Append("<span class=\"ad\">Duration: ").Append(elapsed).Append("</span>");

                sb.Append("</summary><div class=\"aa\">");

                // The writer closes the banner with br2 and then br: two blank lines, of which one is
                // the separator and the second is the template saying it twice. Both would render as an
                // empty line under the pill, so the leading run is collapsed to the single one the
                // layout wants. Only the leading run — blanks further down belong to the payload and
                // are left exactly as they were written.
                var body = i + 1;

                while (body + 1 < end && lines[body].Trim().Length == 0 && lines[body + 1].Trim().Length == 0)
                    body++;

                // hasEmbeddedCurl rides down unchanged while `elapsed` is per-transaction: the first is
                // a property of the FILE and re-deciding it per range is what RenderRange exists to
                // prevent, the second is measured from this banner's own two stamps.
                RenderRange(sb, lines, body, end, baseName, Join(baseName, ActionName(action)), hasEmbeddedCurl, elapsed);

                sb.Append("</div></details>");
                i = end;
                continue;
            }

            if (trimmed.StartsWith(FileHeaderPrefix, StringComparison.Ordinal))
            {
                AppendFileHeader(sb, trimmed);
                i++;

                // The writer underlines the header with 70 '='. The rendered block already carries a
                // bottom border, so that rule would just be a second line under the same thing.
                if (i < to && IsRule(lines[i].Trim()))
                    i++;

                continue;
            }

            // The "🔚" terminator is a marker for whoever greps the raw file; on the page the last
            // block ending is already obvious. Dropped from the render, still in ?raw=1.
            if (trimmed == Finished)
            {
                i++;
                continue;
            }

            if (IsRule(trimmed))
            {
                sb.Append("<hr class=\"rl\">");
                i++;
                continue;
            }

            AppendPlainLine(sb, line);
            i++;
        }
    }

    /// <summary>Renders one Request or Response block as a collapsible section; returns the index just past it.</summary>
    /// <param name="hasEmbeddedCurl">
    /// The file-level format answer, from <see cref="RenderRange"/>. Selects between rendering the
    /// capture's own cURL block and synthesizing one below.
    /// </param>
    /// <param name="duration">
    /// The transaction's round trip, shown under the Response block's "Reply Time:" and ignored on a
    /// Request — the interval ends at the reply, and that is the stamp it belongs beside.
    /// </param>
    /// <param name="isLegacyReply">
    /// True when the block was opened by a legacy reply marker rather than by <see cref="ResponseBanner"/>.
    /// Two things follow from it: the block ends at the next reply rather than at its own second marker
    /// line, and the walk starts ON <paramref name="start"/> instead of past it — a modern banner is pure
    /// decoration, but the legacy marker CARRIES the reply stamp, and skipping it would drop the one
    /// timestamp the block has.
    /// </param>
    private static int RenderBlock(StringBuilder sb, string[] lines, int start, bool isRequest, string filePrefix, bool hasEmbeddedCurl, string duration = null, bool isLegacyReply = false)
    {
        var end = FindBlockEnd(lines, start + 1, insideLegacyReply: isLegacyReply);
        var blockFile = Join(filePrefix, isRequest ? "request" : "response");

        // A legacy reply has no "Reply Time:" label: its stamp rides inline on the marker line. Lift it
        // into the grammar's own label + rule + value so the block reads like the modern one it stands in
        // for — and so the round trip lands beside the stamp it is measured TO, which is the only place
        // that row makes sense. Same transformation the file header already gets, one line further down.
        //
        // Read here, before the summary, because the payload decides two things ABOUT the summary: whether
        // the block is a failure and so what colour its border takes.
        string legacyStamp = null;
        string legacyPayload = null;
        var contentStart = start + 1;
        var payloadMarker = -1;

        if (isLegacyReply)
        {
            LegacyReplyMarker(lines[start].Trim(), out legacyStamp);

            // The marker line is content only when it carried no stamp to lift out of it; otherwise the
            // label below replaces it and re-emitting it would say the same thing twice.
            contentStart = legacyStamp is null ? start : start + 1;

            payloadMarker = FindLegacyPayloadMarker(lines, contentStart, end);

            if (payloadMarker >= 0)
                legacyPayload = ReadLegacyReplyPayload(lines, payloadMarker + 1, end);
        }

        // An exception is not something the remote service returned, and the block carrying it has no HTTP
        // status to be coloured by — the call never got one. Treated as a server-side failure all the
        // same, because that is what it is and reading the page should not require noticing that this one
        // block is uncoloured. The marker is 🔴 rather than the 5xx ⛔ precisely so the two stay
        // distinguishable: one is a status the remote service sent, the other is a call that never completed.
        var isException = legacyPayload is not null
            && legacyPayload.StartsWith(ExceptionPrefix, StringComparison.Ordinal);

        // Three pieces rather than one string, because the emoji between them is wrapped in its own
        // span to be sized — see AppendStatusEmoji — and AppendEscaped would render that as text.
        string summaryLead;
        int? summaryCode = null;
        string summaryTail = null;
        string statusClass = null;
        string summaryUrl = null;

        if (isRequest)
        {
            // Kept as its own value rather than folded into the summary text: the summary carries a copy
            // button, and what that button copies is the URL alone — no method, no proxy marker.
            summaryUrl = FindSectionValue(lines, start + 1, end, UrlLabel);
            summaryLead = "Request";
        }
        else
        {
            // The response's Headers section opens with the status line, so the same lookup serves
            // both the summary text and the block's border colour.
            var status = FindSectionValue(lines, start + 1, end, HeadersLabel);

            if (status is null)
            {
                summaryLead = "Response";
            }
            else
            {
                summaryLead = "Response  —  ";
                summaryTail = status;

                if (TryStatusCode(status, out var code))
                    summaryCode = code;
            }

            // The written status wins where there is one: a remote service that answered 500 and then threw on
            // the way back is still a 500, and that is the more specific fact.
            statusClass = StatusClass(status, "s") ?? (isException ? "s5" : null);
        }

        sb.Append("<details class=\"bk ").Append(isRequest ? "rq" : "rs");
        if (statusClass is not null)
            sb.Append(' ').Append(statusClass);
        sb.Append("\" open><summary>");
        AppendEscaped(sb, summaryLead);

        if (summaryCode is { } summaryStatus)
        {
            AppendStatusEmoji(sb, summaryStatus);
            sb.Append(' ');
        }

        if (summaryTail is not null)
            AppendEscaped(sb, summaryTail);

        // Trails the caption rather than leading it, so a collapsed block reads "Response 🔴" — the noun
        // first, then what happened to it. Wrapped in .se for the same reason the status emoji are: text
        // renders at the body's size beside the icon masks and comes out visibly smaller.
        if (isException)
            sb.Append(" <span class=\"se\">").Append(ExceptionMarker).Append("</span>");

        // The request's URL is emitted with the same spans the Url: line uses, so the summary reads the
        // same way and the copy button below finds .ur exactly where it does on that line.
        if (summaryUrl is not null)
        {
            sb.Append("  —  ");
            AppendSummaryUrl(sb, summaryUrl);
        }

        // No copy/save at block level, deliberately. What you want off a request or a response is its
        // payload, and a block's text necessarily includes the section labels and the nested panels'
        // own summaries — button captions included — because innerText reads whatever is rendered.
        // The payload panels below carry the actions; the toolbar covers the whole-file case.
        //
        // The sideways watermark opens the body: a payload runs for screens at a time, and by the
        // middle of one the summary that named it is long gone. Sticky, so it rides down the block it
        // belongs to and leaves with it — see .bl for why it costs no layout.
        sb.Append("</summary><div class=\"bb\"><span class=\"bl\">")
          .Append(isRequest ? "Request" : "Response")
          .Append("</span>");

        var blockDuration = isRequest ? null : duration;

        // The lifted stamp, shaped exactly like the section it replaces — label, rule, value — with the
        // round trip under it, so a legacy reply carries the same two rows a modern Response block opens
        // with. Spent here rather than left to the walk, which will never meet a "Reply Time:" label in a
        // capture that does not contain one.
        if (legacyStamp is not null)
        {
            sb.Append("<div class=\"l lb\">").Append(TimeLabelReply).Append("</div><hr class=\"rl\">");
            AppendTimeLine(sb, legacyStamp);

            if (blockDuration is not null)
            {
                AppendDurationSection(sb, blockDuration);
                blockDuration = null;
            }
        }

        // A legacy reply's payload is NOT delimited — there is no "⟦ ⟧" pair to bound it — so its
        // "#### Replay:" marker bounds it instead: everything from that marker to the end of the block is
        // the body. Rendered as the same foldable panel a delimited payload gets, which is what puts an
        // exception's stack trace (or a legacy SOAP reply's XML) behind copy/save and through the colorizer
        // instead of leaving it as a run of unstyled lines. The marker itself is decoration and is dropped,
        // exactly the way the 🔚 terminator is.
        if (payloadMarker < 0)
        {
            RenderBlockLines(sb, lines, contentStart, end, blockFile, blockDuration);
        }
        else
        {
            RenderBlockLines(sb, lines, contentStart, payloadMarker, blockFile, blockDuration);
            AppendLegacyReplyPayload(sb, legacyPayload, blockFile, isException);
        }

        // A capture written since the cURL move carries no cURL: section — it is synthesized here from
        // the Url:/Headers:/Body: sections just rendered, plus the Transmit: facts. An older capture
        // already had its embedded block rendered by RenderBlockLines above, so this is skipped for it.
        // Both shapes stay renderable indefinitely: archived logs are never rewritten.
        if (isRequest && !hasEmbeddedCurl)
            AppendSynthesizedCurl(sb, lines, start + 1, end, blockFile);

        sb.Append("</div></details>");
        return end;
    }

    /// <summary>
    /// True when the capture carries an EMBEDDED cURL block — i.e. it was written before the cURL
    /// move. Deliberately takes no range: the answer is a property of the file, and a parameter to
    /// vary would be an invitation to re-decide it per transaction, which
    /// <see cref="RenderRange"/> exists to prevent.
    /// </summary>
    /// <remarks>
    /// The test is the section test, not a text match. Matching any line reading "cURL:" let a
    /// payload that happens to contain one suppress the synthesized panel for the whole document —
    /// looser than the renderer's own label rule two functions away, and wrong in the direction that
    /// silently removes the feature this PR adds.
    /// </remarks>
    private static bool HasCurlSection(string[] lines) =>
        FindSectionStart(lines, 0, lines.Length, CurlLabel, requireRule: true) >= 0;

    /// <summary>
    /// Rebuilds the cURL panel from the block's own sections.
    /// </summary>
    /// <remarks>
    /// The two unusable cases are NOT the same and are answered differently.
    /// <list type="bullet">
    /// <item>
    /// <b>No <c>Url:</c> section</b> — the block is not an HTTP request at all (a Request banner
    /// carrying only <c>MachineName:</c>, say). There is nothing to repro, so nothing is rendered;
    /// a marker here would be noise on a block that never had a command. Pinned by
    /// <c>A_request_block_with_no_url_section_is_skipped_rather_than_rendered_broken</c>.
    /// </item>
    /// <item>
    /// <b>A <c>Url:</c> section that does not parse</b> — the block IS a request and the reader
    /// cannot be told so silently. Returning here made the feature vanish with no trace of having
    /// been attempted, indistinguishable from a deploy that had not shipped it yet, on exactly the
    /// captures where knowing the writer emitted an unexpected shape matters most.
    /// <see cref="Curl.Build"/> already answers its own failures with a visible
    /// <c>&lt;Unable to generate cURL: …&gt;</c>; this matches it.
    /// </item>
    /// <item>
    /// <b>A <c>Body:</c> section whose payload is truncated</b> — same argument, one level down.
    /// <see cref="ReadDelimitedSection"/> refuses half a body (half a <c>-d</c> argument is worse
    /// than none), which left a SYNTACTICALLY COMPLETE command that simply had no <c>-d</c> — a
    /// reader cannot tell it from a genuine GET, and copying it replays the call with an empty body.
    /// A missing <c>Body:</c> section is still silent; a present-but-unusable one gets a marker.
    /// </item>
    /// </list>
    /// </remarks>
    private static void AppendSynthesizedCurl(StringBuilder sb, string[] lines, int from, int to, string blockFile)
    {
        var urlLine = FindSectionValue(lines, from, to, UrlLabel);
        if (string.IsNullOrWhiteSpace(urlLine))
            return;

        var match = UrlLinePattern().Match(urlLine);

        string command;
        if (!match.Success)
        {
            command = $"<Unable to generate cURL: the Url: line is not \"[METHOD] url\" — {urlLine}>";
        }
        else
        {
            var method = match.Groups["method"].Value;

            // A proxified request is logged as "~ https://real/target": the tilde marks it for a reader
            // and is not part of the URL.
            var url = match.Groups["rest"].Value.Trim().TrimStart('~').Trim();

            var headers = ReadHeaderPairs(lines, from, to);
            var body = ReadDelimitedSection(lines, from, to, BodyLabel, RequestBodyOpen, RequestBodyClose, out var bodyTruncated);

            CurlTransmitFacts.TryParse(FindSectionValue(lines, from, to, CurlTransmitFacts.SectionLabel), out var facts);

            command = Curl.Build(method, url, headers, body, facts);

            // The command above is complete and wrong: without this line it is indistinguishable from
            // one for a request that carried no body at all.
            if (bodyTruncated)
                command += $"{Environment.NewLine}<Body: omitted — the capture's payload is not terminated>";
        }

        // Folded by default, like the embedded block it replaces.
        AppendPanelStart(sb, CurlLabel, startOpen: false);

        AppendPayloadPanel(sb, Join(blockFile, "curl"), "txt", LogBodyColorizer.Curl(command));

        sb.Append(PanelEnd);
    }

    /// <summary>
    /// Reads the "Headers:" section back into name/value pairs.
    /// </summary>
    /// <remarks>
    /// Two shapes reach this method. "Accept: application/json" is what every writer emits now — the
    /// public-API log always did, and the remote service log joined it when FormatTextColumns was dropped.
    /// "Accept        application/json"
    /// is the column-aligned form the remote service log wrote before that; captures full of it are still on
    /// disk and still opened, so it stays supported rather than being migrated.
    /// </remarks>
    private static List<(string Name, string Value)> ReadHeaderPairs(string[] lines, int from, int to)
    {
        var pairs = new List<(string, string)>();

        var i = FindSectionStart(lines, from, to, HeadersLabel);
        if (i < 0)
            return pairs;

        for (; i < to; i++)
        {
            var trimmed = lines[i].Trim();

            if (trimmed.Length == 0 || IsSectionLabel(lines, i, to))
                break;

            // A response block's Headers: section opens with the status line, which is not a header.
            if (StatusLinePattern().IsMatch(trimmed))
                continue;

            // The colon shape is tried FIRST, but only when the text before the colon is a bare token.
            // A header NAME never contains whitespace, so "Name: value" is unambiguous — whereas the
            // column shape's value routinely contains a colon ("Date  Mon, 01 Jan 2026 00:00:00 GMT"),
            // and its name-side text would then carry the column gap and be rejected here.
            //
            // Trying the double-space gap first, as this did, mis-split any colon-form header whose
            // VALUE contains two spaces: "X-Note: a  b" became name "X-Note: a", value "b", and the
            // corrupt pair went straight into a -H argument of the synthesized cURL.
            var colon = trimmed.IndexOf(':');
            if (colon > 0 && !trimmed.AsSpan(0, colon).ContainsAny(' ', '\t'))
            {
                pairs.Add((trimmed[..colon].Trim(), trimmed[(colon + 1)..].Trim()));
                continue;
            }

            var gap = trimmed.IndexOf("  ", StringComparison.Ordinal);
            if (gap > 0)
                pairs.Add((trimmed[..gap].Trim(), trimmed[(gap + 2)..].Trim()));
        }

        return pairs;
    }

    /// <summary>The payload between a labelled section's delimiters, or null.</summary>
    /// <param name="truncated">
    /// True only for the one case the caller must report: the section IS there and its payload opens,
    /// but never closes. Every other "no body" answer — no section, no opening delimiter — is a block
    /// that legitimately carries none, and is not worth a marker.
    /// </param>
    private static string ReadDelimitedSection(string[] lines, int from, int to, string label, char open, char close, out bool truncated)
    {
        truncated = false;

        var i = FindSectionStart(lines, from, to, label);
        if (i < 0)
            return null;

        while (i < to && lines[i].Trim().Length == 0)
            i++;

        if (i >= to)
            return null;

        if (!IsDelimiterLine(lines[i].Trim(), open))
            return null;

        var start = i + 1;
        var end = FindDelimiterLine(lines, start, to, close);

        // Unlike RenderBodyPanel, an unterminated payload yields nothing here rather than the rest of
        // the block: this feeds a cURL -d argument, where half a body is worse than no body. The flag
        // is what keeps "worse than no body" from silently becoming "looks like no body".
        truncated = end < 0;
        return truncated ? null : string.Join("\n", lines, start, end - start);
    }

    /// <summary>
    /// Index of the first content line of a labelled section — past the label and its rule — or -1.
    /// </summary>
    /// <param name="requireRule">
    /// When true, a matching label with no rule under it is NOT a section and the search continues.
    /// That is the stricter reading, and it is what tells a real section header from a payload line
    /// that happens to read like one: the writers always emit label + rule + content.
    /// </param>
    private static int FindSectionStart(string[] lines, int from, int to, string label, bool requireRule = false)
    {
        for (var i = from; i < to; i++)
        {
            if (!string.Equals(lines[i].Trim(), label, StringComparison.Ordinal))
                continue;

            var at = i + 1;

            if (at < to && IsRule(lines[at].Trim()))
                at++;
            else if (requireRule)
                continue;

            return at;
        }

        return -1;
    }

    private static void RenderBlockLines(StringBuilder sb, string[] lines, int from, int to, string blockFile, string duration)
    {
        var section = Section.None;
        var i = from;

        // The column the CURRENT Headers: section pads its values out to. Zero everywhere else, and
        // re-measured per section, so a long name in the response does not move the request's values.
        var headerValueColumn = 0;

        // Spent on the first value under the Time label and then cleared, so a block carrying more than
        // one stamp still shows the round trip once. Already null on a Request block and on a capture
        // whose two stamps could not be read.
        var pendingDuration = duration;

        while (i < to)
        {
            var line = lines[i];
            var trimmed = line.Trim();

            if (trimmed.Length == 0)
            {
                AppendBlank(sb);
                i++;
                continue;
            }

            if (IsRule(trimmed))
            {
                sb.Append("<hr class=\"rl\">");
                i++;
                continue;
            }

            if (IsSectionLabel(lines, i, to))
            {
                // "Body:" and "cURL:" own the panel that follows them, so label + rule + payload
                // collapse into one foldable section with its own copy button.
                if (TryRenderPanelSection(sb, lines, i, to, blockFile, out var afterPanel))
                {
                    section = Section.None;
                    i = afterPanel;
                    continue;
                }

                section = SectionOf(trimmed);
                sb.Append("<div class=\"l lb\">");
                AppendEscaped(sb, trimmed);

                // The whole section in one go, in the same "Name:Value" form the per-line button
                // produces — so a set of headers pastes into a request exactly as a single one does.
                // It sits on the label because that is the only element the section actually has: the
                // header lines are the label's siblings, not its children, so the script walks forward
                // from here rather than querying a container.
                if (section == Section.Headers)
                {
                    // Measured off the label, before a line of the section is written: every row is
                    // padded out to one column, and that column is not known until all of them have
                    // been seen.
                    headerValueColumn = MeasureHeaderValueColumn(lines, i + 1, to);

                    sb.Append("<button type=\"button\" class=\"hc i-copy\" data-act=\"headers\" title=\"Copy every header in this section\"></button>");
                }

                sb.Append("</div>");
                i++;
                continue;
            }

            // An orphan delimiter — a payload whose label was lost. Still rendered, just unlabelled.
            if (trimmed.Length == 1 && TryBodyDelimiter(trimmed[0], out var closing, out var isCurl))
            {
                i = RenderBodyPanel(sb, lines, i, to, closing, isCurl, Join(blockFile, isCurl ? "curl" : "body"));
                continue;
            }

            switch (section)
            {
                case Section.Headers:
                    AppendHeaderLine(sb, line, headerValueColumn);
                    break;
                case Section.Url:
                    AppendUrlLine(sb, line);
                    break;
                case Section.Time:
                    AppendTimeLine(sb, line);

                    // Beside the stamp the interval is measured TO, so the pair reads as "replied at
                    // this time, and that took this long" — and ahead of Headers:, which is where the
                    // response proper starts.
                    if (pendingDuration is not null)
                    {
                        AppendDurationSection(sb, pendingDuration);
                        pendingDuration = null;
                    }

                    break;
                default:
                    AppendPlainLine(sb, line);
                    break;
            }

            i++;
        }
    }

    /// <summary>
    /// Renders a "Body:" / "cURL:" label together with the payload panel below it as one foldable
    /// section. Returns false — leaving the label to be rendered normally — when what follows is not a
    /// delimited payload.
    /// </summary>
    private static bool TryRenderPanelSection(StringBuilder sb, string[] lines, int index, int to, string blockFile, out int next)
    {
        next = index;

        var label = lines[index].Trim();
        if (label is not (BodyLabel or CurlLabel))
            return false;

        var at = index + 1;
        if (at >= to || !IsRule(lines[at].Trim()))
            return false;

        at++;
        while (at < to && lines[at].Trim().Length == 0)
            at++;

        if (at >= to)
            return false;

        var delimiter = lines[at].Trim();
        if (delimiter.Length != 1 || !TryBodyDelimiter(delimiter[0], out var closing, out var isCurl))
            return false;

        AppendPanelStart(sb, label, startOpen: !isCurl);

        next = RenderBodyPanel(sb, lines, at, to, closing, isCurl, Join(blockFile, isCurl ? "curl" : "body"));

        sb.Append(PanelEnd);
        return true;
    }

    /// <summary>
    /// Index of the legacy reply's <c>"#### Replay:"</c> payload marker within <c>[from, to)</c>, or -1.
    /// </summary>
    private static int FindLegacyPayloadMarker(string[] lines, int from, int to)
    {
        for (var i = from; i < to; i++)
            if (LegacyReplyMarker(lines[i].Trim(), out _) == LegacyReply.Payload)
                return i;

        return -1;
    }

    /// <summary>
    /// A legacy reply's undelimited payload — the lines in <c>[from, to)</c> — or null when there is none.
    /// </summary>
    /// <remarks>
    /// The blank lines the writer leaves either side of the payload are its separators, not content, so
    /// they come off here: a leading blank inside <c>.bc</c> would be copied and saved along with the
    /// payload, the same class of defect as a button caption reaching the clipboard.
    /// </remarks>
    private static string ReadLegacyReplyPayload(string[] lines, int from, int to)
    {
        var contentStart = from;
        while (contentStart < to && lines[contentStart].Trim().Length == 0)
            contentStart++;

        var contentEnd = to;
        while (contentEnd > contentStart && lines[contentEnd - 1].Trim().Length == 0)
            contentEnd--;

        return contentEnd <= contentStart
            ? null
            : string.Join("\n", lines, contentStart, contentEnd - contentStart);
    }

    /// <summary>
    /// Renders a legacy reply's payload as the same foldable panel a delimited body gets — labelled
    /// <c>Exception:</c> and stack-trace-coloured when it is one, <c>Body:</c> otherwise.
    /// </summary>
    /// <remarks>
    /// <b>Nothing is emitted when the payload is empty</b> — a reply logged with no body at all is exactly
    /// the case where a label over an empty panel claims something the capture does not say.
    /// <para>
    /// The <c>"Exception :: "</c> prefix comes off because the label now carries that word: leaving both
    /// says it twice, and what a reader copies out of this panel should be the exception, not the log's
    /// own annotation of it.
    /// </para>
    /// </remarks>
    private static void AppendLegacyReplyPayload(StringBuilder sb, string payload, string blockFile, bool isException)
    {
        if (string.IsNullOrEmpty(payload))
            return;

        if (isException)
        {
            var trace = payload[ExceptionPrefix.Length..];

            AppendPanelStart(sb, ExceptionLabel, startOpen: true);
            AppendPayloadPanel(sb, Join(blockFile, "exception"), "txt", LogBodyColorizer.StackTrace(trace));
            sb.Append(PanelEnd);
            return;
        }

        AppendPanelStart(sb, BodyLabel, startOpen: true);

        AppendPayloadPanel(sb, Join(blockFile, "body"),
            LogBodyColorizer.FileExtension(payload), LogBodyColorizer.Colorize(payload));

        sb.Append(PanelEnd);
    }

    /// <summary>Captures the lines between the body delimiters, colorizes them, returns the index just past the close.</summary>
    private static int RenderBodyPanel(StringBuilder sb, string[] lines, int openIndex, int to, char closing, bool isCurl, string file)
    {
        var contentStart = openIndex + 1;
        var closeIndex = FindDelimiterLine(lines, contentStart, to, closing);

        // An unterminated body (truncated capture) takes the rest of the block rather than being lost.
        var contentEnd = closeIndex < 0 ? to : closeIndex;
        var body = contentEnd > contentStart
            ? string.Join("\n", lines, contentStart, contentEnd - contentStart)
            : string.Empty;

        // A cURL command is a shell one-liner whatever the payload was; only a body gets sniffed.
        AppendPayloadPanel(sb, file, isCurl ? "txt" : LogBodyColorizer.FileExtension(body),
            isCurl ? LogBodyColorizer.Curl(body) : LogBodyColorizer.Colorize(body));

        return closeIndex < 0 ? to : closeIndex + 1;
    }

    /// <summary>
    /// The <c>&lt;details class="pn"&gt;</c> wrapper an <see cref="AppendPayloadPanel"/> sits in —
    /// opening tag and label. Closed with <see cref="PanelEnd"/>.
    /// </summary>
    /// <remarks>
    /// Extracted for the same reason as the payload panel itself, one level out: both writers — the
    /// embedded-block walk and the synthesized cURL — emitted this byte for byte, differing only in
    /// <c>startOpen</c>. Two copies of the markup a stylesheet and a script both select on is two
    /// places for a class name to drift.
    /// </remarks>
    /// <param name="startOpen">
    /// False for a cURL panel: it is the longest block on the page, it duplicates the headers and body
    /// already shown above it, and it is only wanted when you are about to replay the call.
    /// </param>
    private static void AppendPanelStart(StringBuilder sb, string label, bool startOpen)
    {
        sb.Append("<details class=\"pn\"").Append(startOpen ? " open" : null).Append("><summary><span class=\"lb\">");
        AppendEscaped(sb, label);
        sb.Append("</span></summary>");
    }

    private const string PanelEnd = "</details>";

    /// <summary>
    /// The <c>.bd</c> / actions / <c>.bc</c> payload panel — the inside of a <c>&lt;details&gt;</c>,
    /// written in exactly one place.
    /// </summary>
    /// <remarks>
    /// The actions live inside the panel but as a SIBLING of <c>.bc</c>, never within it: <c>.bc</c> is
    /// the element whose innerText gets copied, and a button inside it would put its own caption in the
    /// clipboard. Both writers — the embedded-block walk and the synthesized cURL — must emit this
    /// byte for byte, because the script resolves <c>.bc</c> and the tests match on the closing
    /// sequence, so it is one method rather than two copies that have to be kept equal by hand.
    /// </remarks>
    private static void AppendPayloadPanel(StringBuilder sb, string file, string extension, string colorizedHtml)
    {
        sb.Append("<div class=\"bd\">");
        AppendActions(sb, ".bc", file, extension);
        sb.Append("<div class=\"bc\">").Append(colorizedHtml).Append("</div></div>");
    }

    /// <summary>
    /// Index of the first line in <c>[from, to)</c> that is exactly <paramref name="delimiter"/>, or -1.
    /// </summary>
    private static int FindDelimiterLine(string[] lines, int from, int to, char delimiter)
    {
        for (var i = from; i < to; i++)
            if (IsDelimiterLine(lines[i].Trim(), delimiter))
                return i;

        return -1;
    }

    /// <summary>A payload delimiter owns its whole line — that is what stops one inside a body matching.</summary>
    private static bool IsDelimiterLine(string trimmed, char delimiter) =>
        trimmed.Length == 1 && trimmed[0] == delimiter;

    #endregion Document walk

    #region Line rendering

    /// <summary>
    /// Renders the "######## Service: [X] #### Id: [Y] #### BaseId: Z" line as one labelled line per
    /// field. Falls back to the raw line when the shape is not recognized, so an unfamiliar header is
    /// still shown rather than swallowed.
    /// </summary>
    private static void AppendFileHeader(StringBuilder sb, string trimmed)
    {
        var fields = ParseFileHeader(trimmed);

        if (fields.Count == 0)
        {
            sb.Append("<div class=\"l fh raw\">");
            AppendEscaped(sb, trimmed);
            sb.Append("</div>");
            return;
        }

        sb.Append("<div class=\"fh\">");

        foreach (var (key, value) in HeaderRows(fields))
        {
            // The colon is emitted rather than added by a ::after, so the label reads the same in the
            // markup, in a selection and in anything that copies the page.
            sb.Append("<div class=\"l fi\"><span class=\"fk\">");
            AppendEscaped(sb, key);
            sb.Append(":</span><span class=\"fv\">");
            AppendEscaped(sb, value);
            sb.Append("</span></div>");
        }

        sb.Append("</div>");
    }

    /// <summary>
    /// The header as it is shown: <c>Service → "Northwind [398]"</c> and
    /// <c>ServiceBase → "Northwind [400023]"</c>, with the standalone <c>Id</c> row folded into the first.
    /// </summary>
    /// <remarks>
    /// The two identifiers now read the same way — name then number in brackets — because they answer
    /// the same question at two levels: which install, and which integration. Folding <c>Id</c> in is
    /// what makes that symmetry possible; on its own it was a bare number on a line of its own, which is
    /// the least useful row a three-row header could spend itself on.
    /// <para>
    /// Every rewrite here is conditional on the field actually being present, because this same header
    /// grammar carries the public-API captures (<c>Api</c> / <c>Office</c> / <c>User</c>), which have
    /// neither a Service field nor a BaseId and must pass through untouched.
    /// </para>
    /// </remarks>
    private static IEnumerable<(string Key, string Value)> HeaderRows(List<(string Key, string Value)> fields)
    {
        var id = fields.FirstOrDefault(f => string.Equals(f.Key, "Id", StringComparison.Ordinal)).Value;
        var hasServiceField = fields.Any(f => IsServiceHeaderKey(f.Key));

        // Only dropped when there is a Service row to fold it into — otherwise the number would vanish.
        var folded = hasServiceField && !string.IsNullOrEmpty(id);

        foreach (var (key, value) in fields)
        {
            if (folded && string.Equals(key, "Id", StringComparison.Ordinal))
                continue;

            if (folded && IsServiceHeaderKey(key))
                yield return (key, value + " [" + id + "]");
            else
                yield return (key, value);
        }
    }

    /// <summary>
    /// Whether a file-header field names the remote service. The current writers label it
    /// <c>Service</c>; captures written before that label changed use the older spelling, which is
    /// matched here by its letters so both forms fold the <c>Id</c> row the same way.
    /// </summary>
    private static bool IsServiceHeaderKey(string key) =>
        string.Equals(key, "Service", StringComparison.Ordinal)
        || (key is { Length: 8 }
            && key[0] == 'S' && key[1] == 'u' && key[2] == 'p' && key[3] == 'p'
            && key[4] == 'l' && key[5] == 'i' && key[6] == 'e' && key[7] == 'r');

    /// <summary>
    /// Splits the file header into its "Key: Value" fields. Empty when the line does not have that
    /// shape — every caller treats that as "fall back", never as an error.
    /// </summary>
    private static List<(string Key, string Value)> ParseFileHeader(string trimmed)
    {
        var fields = new List<(string, string)>(3);

        foreach (var segment in trimmed.TrimStart('#').Split(FieldSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var text = segment.Trim();
            var colon = text.IndexOf(':');
            if (colon <= 0 || colon == text.Length - 1)
                return [];

            var key = text[..colon].Trim();
            var value = CleanFileHeaderValue(text[(colon + 1)..]);

            if (key.Length == 0 || value.Length == 0)
                return [];

            fields.Add((key, value));
        }

        // One field is more likely a coincidence than a header; the writers always emit three.
        return fields.Count >= 2 ? fields : [];
    }

    /// <summary>Unwraps "[Northwind]" to "Northwind", and takes the legacy writer's stray ")" with it.</summary>
    private static string CleanFileHeaderValue(string value)
    {
        value = value.Trim();

        if (value.StartsWith('['))
        {
            var close = value.IndexOf(']');
            if (close > 1)
                return value[1..close].Trim();
        }

        return value.TrimEnd(')').Trim();
    }

    /// <summary>
    /// The gap between a header's separator and its value in the widest row of a section. Every
    /// shorter row is padded out to match it, which is what makes the section read as a table.
    /// </summary>
    /// <remarks>
    /// One space is enough for the colon shape — the colon is the delimiter, so "Name: value" cannot
    /// be misread however tight the gap. The legacy column shape has no delimiter at all: its name and
    /// its value are told apart by the gap alone, and at one space "X-ServiceAction BookingData"
    /// reads as a single phrase. Three is what the writer's own formatter left between columns, and it
    /// is what that shape keeps.
    /// </remarks>
    private const int HeaderGapColon = 1;

    private const int HeaderGapColumn = 3;

    /// <summary>
    /// The column one <c>Headers:</c> section starts its values at — its widest name, that name's
    /// separator, and the gap. Zero when the section holds no header to measure.
    /// </summary>
    /// <remarks>
    /// The section is a table, and it now takes the renderer to make it one. Names were written padded
    /// to a common width until the writers moved to <c>"Name: Value"</c>
    /// — the right call on disk, where
    /// a width-of-the-widest-name offset made the same header land at a different column in every
    /// capture, but it left the viewer showing a ragged list. Alignment belongs here anyway: it is a
    /// property of how a capture is READ, and measuring at render time gives it to both shapes off one
    /// rule, so a section looks the same whichever way it was written.
    /// <para>
    /// Measured per section rather than per capture, so a long name in the response does not push the
    /// request's values out — and off the raw lines rather than <see cref="ReadHeaderPairs"/>, because
    /// what has to line up is what <see cref="AppendHeaderLine"/> will actually emit.
    /// </para>
    /// </remarks>
    private static int MeasureHeaderValueColumn(string[] lines, int from, int to)
    {
        var widest = 0;
        var colonForm = false;

        for (var i = from; i < to; i++)
        {
            var line = lines[i];
            var trimmed = line.Trim();

            // The section runs to the next label — or to a payload delimiter that lost one.
            if (IsSectionLabel(lines, i, to) || (trimmed.Length == 1 && TryBodyDelimiter(trimmed[0], out _, out _)))
                break;

            // A blank line and the label's own rule carry no name. Neither does the status line a
            // response section opens with, nor an indented line, which is the previous value wrapped.
            if (trimmed.Length == 0 || IsRule(trimmed) || char.IsWhiteSpace(line[0]) || StatusLinePattern().IsMatch(trimmed))
                continue;

            var nameEnd = HeaderNameEnd(line, 0);

            if (nameEnd < line.Length && line[nameEnd] == ':')
            {
                colonForm = true;
                nameEnd++;
            }

            if (nameEnd > widest)
                widest = nameEnd;
        }

        return widest == 0 ? 0 : widest + (colonForm ? HeaderGapColon : HeaderGapColumn);
    }

    /// <summary>
    /// Where a header's name ends: at its colon, or at the whitespace run of the legacy column shape —
    /// whichever comes first, which reads BOTH shapes with one scan.
    /// </summary>
    /// <remarks>
    /// "Accept: application/json" (what the writers emit now) ends the name at the colon;
    /// "Accept        application/json" (captures written before that change, still on disk) has no
    /// colon to reach and ends it at the gap. A legacy VALUE routinely contains a colon
    /// ("Date  Mon, 01 Jan 2026 00:00:00 GMT"), but whitespace always precedes it, so the name is
    /// already closed by the time the scan gets there.
    /// </remarks>
    private static int HeaderNameEnd(string line, int start)
    {
        var nameEnd = start;

        while (nameEnd < line.Length && line[nameEnd] != ':' && !char.IsWhiteSpace(line[nameEnd]))
            nameEnd++;

        return nameEnd;
    }

    private static void AppendHeaderLine(StringBuilder sb, string line, int valueColumn)
    {
        var trimmed = line.Trim();

        if (TryStatusCode(trimmed, out var code))
        {
            sb.Append("<div class=\"l ").Append(StatusClass(trimmed, "c")).Append("\">");
            AppendStatusEmoji(sb, code);
            sb.Append(' ');
            AppendEscaped(sb, trimmed);
            sb.Append("</div>");
            return;
        }

        var start = 0;
        while (start < line.Length && char.IsWhiteSpace(line[start]))
            start++;

        if (start >= line.Length)
        {
            AppendBlank(sb);
            return;
        }

        if (start > 0)
        {
            // Indented — a wrapped continuation of the previous header's value, not a new header. Set
            // at the value column rather than at the writer's own indent, so it goes on down the column
            // it belongs to instead of opening a third one.
            sb.Append("<div class=\"l hv\">").Append(' ', valueColumn);
            AppendEscaped(sb, line, start, line.Length - start);
            sb.Append("</div>");
            return;
        }

        var nameEnd = HeaderNameEnd(line, start);
        var hasColon = nameEnd < line.Length && line[nameEnd] == ':';

        // Past the separator and the source's own gap — whatever width that was written at is dropped
        // in favour of the section's column, which is the whole point of measuring one.
        var valueStart = nameEnd + (hasColon ? 1 : 0);
        while (valueStart < line.Length && char.IsWhiteSpace(line[valueStart]))
            valueStart++;

        // The colon is deliberately NOT part of the .hn span: LogHtmlScript's copy buttons
        // build "Name:Value" from the two spans, so a colon inside .hn would paste "Accept::…".
        sb.Append("<div class=\"l hdr\"><span class=\"hn\">");
        AppendEscaped(sb, line, start, nameEnd - start);
        sb.Append("</span>");

        if (hasColon)
            sb.Append(':');

        if (valueStart < line.Length)
        {
            // Never fewer than one space: a name wider than the measured column can only mean this pass
            // and MeasureHeaderValueColumn disagreed about what a header line is, and of the ways that
            // could show, running the name into the value is the one worth ruling out.
            sb.Append(' ', Math.Max(valueColumn - (nameEnd - start) - (hasColon ? 1 : 0), 1));

            sb.Append("<span class=\"hv\">");
            AppendEscaped(sb, line, valueStart, line.Length - valueStart);
            sb.Append("</span>");
        }

        // Icon-only, and it copies "Name: Value" rather than the padded line — that is the form you
        // paste into a request. The script reads both halves out of the spans above, so the text is
        // never duplicated into an attribute.
        sb.Append("<button type=\"button\" class=\"hc i-copy\" title=\"Copy header\"></button></div>");
    }

    /// <summary>
    /// Stands between the date and the time so the eye can split a timestamp without counting digits.
    /// </summary>
    private const string DateTimeSeparator = " " + Separator + " ";

    private static void AppendTimeLine(StringBuilder sb, string line)
    {
        var trimmed = line.Trim();
        var space = trimmed.IndexOf(' ');

        sb.Append("<div class=\"l tm\">");

        // Only a clean "<date> <time>" pair is split. Anything with no space or more than one is left
        // exactly as written — the separator is a reading aid, not a licence to reformat.
        if (space > 0 && space < trimmed.Length - 1 && trimmed.IndexOf(' ', space + 1) < 0)
        {
            AppendEscaped(sb, trimmed, 0, space);
            sb.Append("<span class=\"ts\">").Append(DateTimeSeparator).Append("</span>");
            AppendEscaped(sb, trimmed, space + 1, trimmed.Length - space - 1);
        }
        else
        {
            AppendEscaped(sb, line);
        }

        sb.Append("</div>");
    }

    private static void AppendUrlLine(StringBuilder sb, string line)
    {
        var match = UrlLinePattern().Match(line.Trim());
        if (!match.Success)
        {
            AppendPlainLine(sb, line);
            return;
        }

        // "hdr" so it gets the same hover-revealed copy icon as a header line.
        sb.Append("<div class=\"l hdr\">");
        AppendUrlTokens(sb, match);

        // Copies the URL alone — not the method, not the proxy marker. That is what you paste.
        sb.Append("<button type=\"button\" class=\"hc i-copy\" title=\"Copy URL\"></button></div>");
    }

    /// <summary>
    /// The request block's summary URL — the same tokens the <c>Url:</c> line renders, so the call is
    /// identifiable and copyable with the block folded shut.
    /// </summary>
    /// <remarks>
    /// <b>No copy button here, unlike the <c>Url:</c> line.</b> A <c>&lt;button&gt;</c> is a disallowed
    /// descendant of <c>&lt;summary&gt;</c> — the browser reports it as unreachable for keyboard and
    /// assistive-technology users, because the summary owns the interaction. Nothing is lost: the URL
    /// text itself copies on click, which is why it takes a link's pointer.
    /// </remarks>
    private static void AppendSummaryUrl(StringBuilder sb, string url)
    {
        var match = UrlLinePattern().Match(url.Trim());
        if (!match.Success)
        {
            AppendEscaped(sb, url);
            return;
        }

        AppendUrlTokens(sb, match);
    }

    /// <summary>Method badge, proxy marker, then the URL itself inside <c>.ur</c>.</summary>
    /// <remarks>
    /// Shared by the <c>Url:</c> line and the request summary so the two cannot drift, and so the copy
    /// handler finds <c>.ur</c> in the same place whichever one was clicked.
    /// </remarks>
    private static void AppendUrlTokens(StringBuilder sb, Match match)
    {
        sb.Append("<span class=\"mt\">[");
        AppendEscaped(sb, match.Groups["method"].Value);
        sb.Append("]</span>  ");

        var rest = match.Groups["rest"].Value;

        // "~ <url>" is the proxied form written when RestApiClientOptions.ProxyUrl is set. Whether a call
        // went through relay proxy changes how you read everything below it, so it gets a high-contrast
        // badge rather than a muted tilde.
        if (rest.StartsWith("~ ", StringComparison.Ordinal))
        {
            sb.Append("<span class=\"px\">~</span> ");
            rest = rest[2..];
        }

        // The whole URL stays inside .ur so its dashed border runs the full length; the query's own spans
        // sit nested inside it and simply override the colour.
        sb.Append("<span class=\"ur\" title=\"Copy this URL\">");

        var question = rest.IndexOf('?');
        if (question < 0)
        {
            AppendEscaped(sb, rest);
        }
        else
        {
            AppendEscaped(sb, rest, 0, question);
            sb.Append("<span class=\"qs\">?</span>");
            LogBodyColorizer.AppendQuery(sb, rest[(question + 1)..]);
        }

        sb.Append("</span>");
    }

    private static void AppendPlainLine(StringBuilder sb, string line)
    {
        sb.Append("<div class=\"l\">");
        AppendEscaped(sb, line);
        sb.Append("</div>");
    }

    private static void AppendBlank(StringBuilder sb) => sb.Append("<div class=\"l\"></div>");

    /// <summary>
    /// The status emoji in a span of its own, so CSS can size it to the page's icons.
    /// </summary>
    /// <remarks>
    /// Emoji render at the text's font size, which left these noticeably smaller than the 15px masks
    /// they sit beside in the same row. The span is the only way to reach them — they are text, not an
    /// icon — and it is why the response summary is assembled from three pieces rather than one string:
    /// <see cref="AppendEscaped"/> would turn the markup into visible angle brackets.
    /// </remarks>
    private static void AppendStatusEmoji(StringBuilder sb, int code) =>
        sb.Append("<span class=\"se\">").Append(StatusEmoji(code)).Append("</span>");

    /// <summary>
    /// The round trip as a section of its own, between the Response block's <c>Reply Time:</c> and the
    /// <c>Headers:</c> below it.
    /// </summary>
    /// <remarks>
    /// Shaped like the sections it stands between — label, rule, value — rather than tacked onto the
    /// timestamp line, because it is a different measurement from the stamp above it and someone
    /// scanning labels down the block should find it the way they find every other one. This is the
    /// only section the renderer invents: everything else on the page comes from a line in the capture,
    /// so it carries the same label grammar precisely to avoid reading as something the writer emitted.
    /// </remarks>
    private static void AppendDurationSection(StringBuilder sb, string duration)
    {
        // Matches the blank the writer leaves between its own sections, so the inserted one is spaced
        // like its neighbours instead of crowding the stamp above it.
        AppendBlank(sb);

        sb.Append("<div class=\"l lb\">Duration:</div><hr class=\"rl\"><div class=\"l tm\">")
          .Append(duration)
          .Append("</div>");
    }

    #endregion Line rendering

    #region Grammar

    private static bool IsRule(string trimmed)
    {
        if (trimmed.Length < 4)
            return false;

        foreach (var c in trimmed)
            if (c != '=')
                return false;

        return true;
    }

    /// <summary>The "==== Action: [X] ====" banner that opens a transaction.</summary>
    /// <remarks>
    /// A leading <see cref="Finished"/> is accepted because the writers emit no separator between two
    /// transactions on one capture: <see cref="RestApiResponseExtensions"/> closes its block with the
    /// terminator and <b>no trailing newline</b>, so the next <see cref="RestApiRequestExtensions"/>
    /// banner lands on that same line as "🔚====… Action: […] ====". Every multi-call capture carries
    /// this, and the ones already on disk keep it, so the reader takes both forms rather than the
    /// writers being "corrected" underneath files that cannot be rewritten.
    /// <para>
    /// This predicate also decides where a block ends (<see cref="FindBlockEnd"/>), so missing the
    /// glued form does not merely lose a banner — it runs the whole next transaction into the previous
    /// Response block.
    /// </para>
    /// </remarks>
    private static bool IsActionBanner(string trimmed, out string action)
    {
        action = null;

        if (trimmed.StartsWith(Finished, StringComparison.Ordinal))
            trimmed = trimmed[Finished.Length..].TrimStart();

        if (trimmed.Length == 0 || trimmed[0] != '=')
            return false;

        var at = trimmed.IndexOf(ActionMarker, StringComparison.Ordinal);
        if (at < 0)
            return false;

        var close = trimmed.IndexOf(']', at);
        action = close < 0 ? trimmed[at..] : trimmed[at..(close + 1)];
        return true;
    }

    /// <summary>
    /// Whether <paramref name="trimmed"/> opens a LEGACY reply, and with which of its two lines.
    /// <paramref name="stamp"/> receives the reply time when the line carries one.
    /// </summary>
    /// <remarks>
    /// Two sources still emit this shape and neither can be retired: the three SOAP/WCF
    /// <c>CustomMessageInspector</c> paths write it for every reply, and — the case that surfaced this —
    /// <c>RestApiClient</c>'s catch logs its exception through the same
    /// <c>AfterReceiveReply(reply, status, correlationState)</c> overload, so <b>every failed REST call
    /// pairs a modern Request block with a legacy reply</b>. The shape differs from the modern block in
    /// all three ways that matter to the walk: no <see cref="ResponseBanner"/>, no
    /// <see cref="Finished"/> terminator, and its stamp sits ON the marker line rather than under a label
    /// and a rule.
    /// <para>
    /// Matched by words rather than by literal, because the three variants differ in spacing alone and a
    /// fourth is cheap to emit by accident. The <c>####</c> prefix cannot collide with the file header:
    /// that starts with <see cref="FileHeaderPrefix"/>, eight hashes, whose remainder after four is
    /// another <c>####</c> and never the reply word. Nor with the legacy REQUEST half —
    /// <c>"#### Send Time :"</c>, <c>"#### Url :"</c>, <c>"####Request :"</c> — none of which carries it.
    /// </para>
    /// </remarks>
    private static LegacyReply LegacyReplyMarker(string trimmed, out string stamp)
    {
        stamp = null;

        if (!trimmed.StartsWith(LegacyReplyPrefix, StringComparison.Ordinal))
            return LegacyReply.No;

        var rest = trimmed[LegacyReplyPrefix.Length..].TrimStart();

        if (rest.StartsWith(LegacyReplyWord, StringComparison.OrdinalIgnoreCase))
            rest = rest[LegacyReplyWord.Length..];
        else if (rest.StartsWith(LegacyReplyWordFixed, StringComparison.OrdinalIgnoreCase))
            rest = rest[LegacyReplyWordFixed.Length..];
        else
            return LegacyReply.No;

        rest = rest.TrimStart();

        // "#### Replay:" / "####Replay :" — opens the payload, carries no time of its own.
        if (rest.StartsWith(':'))
            return LegacyReply.Payload;

        if (!rest.StartsWith(LegacyReplyTimeWord, StringComparison.OrdinalIgnoreCase))
            return LegacyReply.No;

        rest = rest[LegacyReplyTimeWord.Length..].TrimStart();

        if (!rest.StartsWith(':'))
            return LegacyReply.No;

        // Still a Stamp line when the value is missing — the marker is what opens the block, and a
        // stamp-less one is a capture cut mid-write, not a line to hand back to the Request block.
        var value = rest[1..].Trim();
        stamp = value.Length == 0 ? null : value;
        return LegacyReply.Stamp;
    }

    /// <summary>A label is a line ending in ':' underlined by a '=' rule — the writers' section marker.</summary>
    private static bool IsSectionLabel(string[] lines, int index, int to)
    {
        var trimmed = lines[index].Trim();
        return trimmed.EndsWith(':') && index + 1 < to && IsRule(lines[index + 1].Trim());
    }

    private static Section SectionOf(string label) => label switch
    {
        HeadersLabel => Section.Headers,
        UrlLabel => Section.Url,
        TimeLabelRequest or TimeLabelReply => Section.Time,
        BodyLabel => Section.Body,
        CurlLabel => Section.Curl,
        _ => Section.Other
    };

    private static bool TryBodyDelimiter(char c, out char closing, out bool isCurl)
    {
        switch (c)
        {
            case RequestBodyOpen:
                closing = RequestBodyClose;
                isCurl = false;
                return true;
            case ResponseBodyOpen:
                closing = ResponseBodyClose;
                isCurl = false;
                return true;
            case CurlOpen:
                closing = CurlClose;
                isCurl = true;
                return true;
            default:
                closing = '\0';
                isCurl = false;
                return false;
        }
    }

    /// <summary>
    /// Index of the line that ends the block: the next banner, the next action, the terminator, or a
    /// legacy reply marker.
    /// </summary>
    /// <param name="insideLegacyReply">
    /// True while walking a legacy reply's OWN block. A legacy reply is two lines — the stamp, then the
    /// payload marker — so a block opened at the stamp must not end at its own follower; only a fresh
    /// stamp starts another reply. A block opened at a bare payload marker (a capture whose stamp was
    /// never written) ends at the next stamp and not at a second bare marker, which errs toward keeping
    /// the payload whole rather than splitting it — the safe direction for a shape that is already damage.
    /// </param>
    private static int FindBlockEnd(string[] lines, int from, bool insideLegacyReply = false)
    {
        for (var i = from; i < lines.Length; i++)
        {
            var trimmed = lines[i].Trim();

            if (trimmed == RequestBanner || trimmed == ResponseBanner || trimmed == Finished)
                return i;

            if (IsActionBanner(trimmed, out _))
                return i;

            // The legacy reply opens a Response block of its own, so it also CLOSES the Request block
            // above it. Without this the exception every failed REST call logs runs on inside the very
            // request that failed, and the transaction shows no reply at all.
            var marker = LegacyReplyMarker(trimmed, out _);

            if (marker == LegacyReply.Stamp || (marker == LegacyReply.Payload && !insideLegacyReply))
                return i;
        }

        return lines.Length;
    }

    /// <summary>
    /// Index of the line that ends an action section: the next action banner, or <paramref name="to"/>.
    /// </summary>
    /// <remarks>
    /// A trailing lone <c>🔚</c> is deliberately <i>not</i> a boundary. It belongs to the transaction it
    /// terminates, and the walk drops it anyway; treating it as the end would leave the blank lines that
    /// follow it stranded outside the section they visually close.
    /// </remarks>
    private static int FindActionEnd(string[] lines, int from, int to)
    {
        for (var i = from; i < to; i++)
            if (IsActionBanner(lines[i].Trim(), out _))
                return i;

        return to;
    }

    /// <summary>
    /// The first value line under <paramref name="label"/> within the block, or null. One line of a
    /// section, where <see cref="FindSectionStart"/> locates the section — the two used to walk the
    /// file with their own copy of "label, then maybe a rule, then content".
    /// </summary>
    private static string FindSectionValue(string[] lines, int from, int to, string label)
    {
        var at = FindSectionStart(lines, from, to, label, requireRule: true);
        if (at < 0 || at >= to)
            return null;

        var value = lines[at].Trim();
        return value.Length == 0 ? null : value;
    }

    /// <summary>
    /// The reply time off a legacy <c>"#### Replay Time: &lt;stamp&gt;"</c> line within <c>[from, to)</c>, or
    /// null. The same fixed <c>yyyy-MM-dd HH:mm:ss.fff</c> as the modern label writes — both come from
    /// <c>CustomMessageInspector.DateTimeFormat</c> — so <see cref="ActionDuration"/> parses either the same way.
    /// </summary>
    private static string LegacyReplyStamp(string[] lines, int from, int to)
    {
        for (var i = from; i < to; i++)
            if (LegacyReplyMarker(lines[i].Trim(), out var stamp) == LegacyReply.Stamp && stamp is not null)
                return stamp;

        return null;
    }

    /// <summary>
    /// How long the transaction in <c>[from, to)</c> took — its <c>Reply Time:</c> less its
    /// <c>Request Time:</c> — or null when the pair cannot be read.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Both stamps come from the same writer and the same clock, so the difference is the round trip
    /// as the caller saw it: remote service time plus transport, which is the number worth having on a pill.
    /// A capture is routinely half a transaction — a request logged and the reply never written, or a
    /// file cut mid-payload — so a missing or unparseable stamp is ordinary, and the pill simply says
    /// nothing rather than guessing.
    /// </para>
    /// <para>
    /// The label is <c>"Reply Time:"</c>, not "Response Time:" — <see cref="RestApiResponseExtensions"/>
    /// writes the former, and <see cref="SectionOf"/> maps both spellings for the same reason.
    /// </para>
    /// </remarks>
    private static string ActionDuration(string[] lines, int from, int to)
    {
        var sent = FindSectionValue(lines, from, to, TimeLabelRequest);

        // The legacy reply writes its stamp INLINE on the marker, where FindSectionValue — which wants a
        // label, a rule, then a value — cannot see it. Without the fallback a failed call loses its
        // duration pill, which is the one number worth having on a timeout.
        var replied = FindSectionValue(lines, from, to, TimeLabelReply) ?? LegacyReplyStamp(lines, from, to);

        if (sent is null || replied is null)
            return null;

        if (!DateTime.TryParseExact(sent, TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
            !DateTime.TryParseExact(replied, TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var stop))
            return null;

        var elapsed = stop - start;

        // A reply stamped before its request is a clock that moved or a file that interleaved two
        // captures, not a call that took negative time. Say nothing rather than print a minus sign
        // the reader then has to explain.
        if (elapsed < TimeSpan.Zero)
            return null;

        // Milliseconds under a second, seconds above it: a remote service call is either "fast enough not to
        // think about" or "the reason you opened this log", and the two want different resolutions.
        return elapsed.TotalSeconds < 1
            ? elapsed.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture) + "ms"
            : elapsed.TotalSeconds.ToString("0.##", CultureInfo.InvariantCulture) + "s";
    }

    private static bool TryStatusCode(string statusLine, out int code)
    {
        code = 0;

        if (string.IsNullOrEmpty(statusLine))
            return false;

        var match = StatusLinePattern().Match(statusLine);
        return match.Success && int.TryParse(match.Groups[1].Value, out code);
    }

    /// <summary>"<paramref name="prefix"/>1".."<paramref name="prefix"/>5" from an HTTP status line, else null.</summary>
    private static string StatusClass(string statusLine, string prefix) =>
        TryStatusCode(statusLine, out var code) && code is >= 100 and <= 599
            ? prefix + (code / 100)
            : null;

    /// <summary>
    /// The emoji this codebase already uses for a status class, so a log reads the same way as the
    /// /Developer/Log grid it was opened from.
    /// </summary>
    /// <remarks>
    /// Mirrors <c>StringExtensions.PrettifyDescription</c> rather than calling it, for two reasons: that
    /// method also emits hard-coded inline colours (<c>green</c>, <c>#b80000</c>) which would fight the
    /// theme system here, and it lives in <c>GeneralExtensions</c>, which this project deliberately does
    /// not reference — its only two are JsonExtensions and Utilities. If the grid's mapping changes,
    /// this is the other place to change.
    /// </remarks>
    private static string StatusEmoji(int code) => code switch
    {
        >= 100 and <= 199 => "ℹ️",
        200 => "✅",
        >= 201 and <= 299 => "🟢",
        >= 300 and <= 399 => "⛓️‍💥",
        >= 400 and <= 499 => "⚠️",
        >= 500 and <= 599 => "⛔",
        _ => "🟠"
    };

    /// <summary>
    /// The <c>&lt;title&gt;</c>: <c>"Log ⣿ Northwind [398] ⣿ Action: Book"</c> — marker, capture, call.
    /// </summary>
    /// <remarks>
    /// The marker is what makes a row of these findable in a tab strip, where the first characters are
    /// all that survive truncation and every capture's own title opens with the same "Service: […]".
    /// It doubles the favicon's "log" for anyone reading the window list rather than the icons.
    /// <para>
    /// The action goes last for the same reason it goes in the filename: a remote service is usually open in
    /// several tabs at once and the call is the only thing telling them apart. It reads in the
    /// remote service's own wording, not the sanitized form the download uses.
    /// </para>
    /// <para>
    /// Both parts are applied to an explicit <c>title</c> argument too — the marker identifies the
    /// <i>page</i> and the action describes the <i>capture</i>, neither of which a caller's chosen name
    /// replaces. Each part drops out silently when the capture has nothing to put there.
    /// </para>
    /// </remarks>
    private static string PageTitle(string title, string action)
    {
        var sb = new StringBuilder("Log");

        if (title.Length > 0)
            sb.Append(' ').Append(Separator).Append(' ').Append(title);

        if (action.Length > 0)
            sb.Append(' ').Append(Separator).Append(" Action: ").Append(action);

        return sb.ToString();
    }

    /// <summary>
    /// The capture's short name — "Northwind [398]" from the file header's first two fields. Empty
    /// when the capture has no header.
    /// </summary>
    /// <remarks>
    /// Not the header line itself. Its labels and its BaseId are what the <i>file</i> needs, and the
    /// page still shows all three fields at the top; a tab strip has room for the remote service and the id
    /// and nothing else, and every capture reading "Service: […] ⣿ Id: […]" puts the one word that
    /// differs where truncation eats it. These are the same two fields <see cref="FileBaseName"/>
    /// builds the download stem from, so the tab and the saved file name the same thing.
    /// <para>
    /// A header shape <see cref="ParseFileHeader"/> does not recognize falls back to the line itself —
    /// the degrade-don't-drop rule the line walk follows — with the writer's <c>"####"</c> runs swapped
    /// for the separator the marker and the timestamps already use.
    /// </para>
    /// </remarks>
    private static string DeriveTitle(string[] lines)
    {
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith(FileHeaderPrefix, StringComparison.Ordinal))
                continue;

            // ParseFileHeader yields nothing unless it found at least two fields, so both are here.
            var fields = ParseFileHeader(trimmed);
            if (fields.Count > 0)
                return fields[0].Value + " [" + fields[1].Value + "]";

            var title = trimmed.Trim('#', ' ').Replace(FieldSeparator, Separator, StringComparison.Ordinal);
            if (title.Length > 0)
                return title;
        }

        return string.Empty;
    }

    /// <summary>
    /// The action the capture opens with — "Confirm" from the "==== Action: [Confirm] ====" banner the
    /// writer emits ahead of the first request. Empty when there is none, which leaves both the title
    /// and the raw download exactly as they were.
    /// </summary>
    /// <remarks>
    /// The scan stops at the first block on purpose. <see cref="IsActionBanner"/> also matches the
    /// <c>🔚</c>-prefixed banner that <i>closes</i> a transaction, so a walk that ran past the first
    /// request would happily name the file after whichever call finished last.
    /// </remarks>
    private static string OpeningAction(string[] lines)
    {
        foreach (var line in lines)
        {
            var trimmed = line.Trim();

            if (trimmed == RequestBanner || trimmed == ResponseBanner)
                break;

            if (IsActionBanner(trimmed, out var action))
                return ActionValue(action);
        }

        return string.Empty;
    }

    /// <summary>
    /// Download name stem for the whole log, taken from the file header's first two bracketed values —
    /// "SampleAir-999" from a remote service capture, "Api-CreateSession" from a public-API one.
    /// </summary>
    private static string FileBaseName(string[] lines)
    {
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith(FileHeaderPrefix, StringComparison.Ordinal))
                continue;

            var stem = new List<string>(2);

            foreach (var (_, value) in ParseFileHeader(trimmed))
            {
                var part = Sanitize(value);
                if (part.Length > 0)
                    stem.Add(part);

                if (stem.Count == 2)
                    break;
            }

            if (stem.Count > 0)
                return string.Join("-", stem);
        }

        return "log";
    }

    /// <summary>The action as the remote service calls it — "Book" from "Action: [Book]".</summary>
    private static string ActionValue(string actionBanner)
    {
        var open = actionBanner.IndexOf('[');
        var close = actionBanner.IndexOf(']', open + 1);
        return open >= 0 && close > open ? actionBanner[(open + 1)..close].Trim() : string.Empty;
    }

    /// <summary>
    /// The same action, reduced to what a filename may contain. Split from <see cref="ActionValue"/>
    /// because the page title wants the remote service's own wording — an action named "Get Fare Rules"
    /// belongs in a tab as those three words and in a download as "Get-Fare-Rules".
    /// </summary>
    private static string ActionName(string actionBanner) => Sanitize(ActionValue(actionBanner));

    private static string Join(string left, string right) =>
        right.Length == 0 ? left : left + "-" + right;

    /// <summary>Keeps a value safe for a download filename on any platform.</summary>
    private static string Sanitize(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var sb = new StringBuilder(value.Length);
        foreach (var c in value.Trim())
        {
            if (char.IsLetterOrDigit(c) || c is '-' or '_' or '.')
                sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '-')
                sb.Append('-');
        }

        return sb.ToString().Trim('-', '.');
    }

    /// <summary>The capture split into lines, with the <c>'\r'</c> of a CRLF terminator removed.</summary>
    /// <remarks>
    /// One string per line, not two. Captures are written with <c>"\r\n"</c>
    /// (<see cref="RestApiStringConstants.br"/>), so the old form — <c>Split('\n')</c> followed by a pass
    /// that re-sliced every line ending in <c>'\r'</c> — allocated a second string for EVERY line of
    /// EVERY capture this viewer renders and dropped the first: 40,000 strings built to keep 20,000 on a
    /// 20,000-line file. Trimming the terminator while cutting the line allocates each line once.
    /// </remarks>
    private static string[] SplitLines(string text)
    {
        if (text.Length == 0)
            return [string.Empty];

        var lines = new string[text.AsSpan().Count('\n') + 1];
        var line = 0;
        var start = 0;

        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '\n')
                continue;

            // The '\r' is part of this terminator only when it sits immediately before the '\n' and
            // inside the current line — a line that IS the '\n' has nothing to trim.
            var end = i > start && text[i - 1] == '\r' ? i - 1 : i;

            lines[line++] = text[start..end];
            start = i + 1;
        }

        // The tail after the last '\n'. A stray trailing '\r' is trimmed here too, as the old pass did.
        lines[line] = text.Length > start && text[^1] == '\r' ? text[start..^1] : text[start..];

        return lines;
    }

    #endregion Grammar
}
