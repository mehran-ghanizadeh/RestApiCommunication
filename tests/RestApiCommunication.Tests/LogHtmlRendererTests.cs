using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using RestApiCommunication.LogViewer;
using Xunit;

namespace RestApiCommunication.Tests;

public class LogHtmlRendererTests
{
    [Fact]
    public void IsLogCapture_recognizes_a_capture()
    {
        Assert.True(LogHtmlRenderer.IsLogCapture(SampleLogs.TwoTransactions));
        Assert.True(LogHtmlRenderer.IsLogCapture(SampleLogs.SoapTransaction));
        Assert.True(LogHtmlRenderer.IsLogCapture(SampleLogs.Truncated));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \r\n  ")]
    [InlineData("Empty Log")]
    [InlineData("An unexpected error occurred while processing. team Support notified!")]
    [InlineData("{\"data\":[],\"recordsTotal\":0}")]
    // Hashes alone are not enough — without the '=' underline this is just a text file.
    [InlineData("######## just some notes\nnothing to see here")]
    public void IsLogCapture_rejects_everything_else(string text) =>
        Assert.False(LogHtmlRenderer.IsLogCapture(text));

    [Fact]
    public void Render_escapes_markup_in_the_response_body()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // The 504 body IS an nginx HTML page. None of it may reach the DOM as live markup — the
        // <title> in particular would otherwise fight the page's own.
        Assert.DoesNotContain("<center>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<h1>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<html>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<title>504 Gateway Time-out</title>", html, StringComparison.Ordinal);

        // It is still shown — as the payload it is, with its tags coloured rather than obeyed.
        Assert.Contains("<span class=\"xt\">center</span>", html, StringComparison.Ordinal);
        Assert.Contains("504 Gateway Time-out", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_emits_one_collapsible_block_per_request_and_response()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        Assert.Equal(2, Count(html, "<details class=\"bk rq\""));
        Assert.Equal(2, Count(html, "<details class=\"bk rs"));

        // Every <details> the page opens is closed — blocks, payload panels and tree nodes alike.
        Assert.Equal(Count(html, "<details class="), Count(html, "</details>"));
    }

    [Fact]
    public void Render_colours_the_response_block_and_status_line_by_status_class()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        Assert.Contains("<details class=\"bk rs s5\"", html, StringComparison.Ordinal);
        Assert.Contains("<details class=\"bk rs s2\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"l c5\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"l c2\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_puts_the_status_line_in_the_response_summary()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        Assert.Contains("Response  —  <span class=\"se\">⛔</span> HTTPS/1.1 504 Gateway Time-out", html, StringComparison.Ordinal);

        // The request summary carries the URL as real tokens, not flat text: same spans the Url: line
        // uses, so it colours the same way and the copy handler finds .ur in the same place. No copy
        // BUTTON though — a <button> is a disallowed descendant of <summary>, which the browser reports
        // as unreachable for keyboard and assistive-technology users. The URL text copies on click, so
        // the affordance survives without the element.
        Assert.Contains(
            "Request  —  <span class=\"mt\">[PATCH]</span>  <span class=\"ur\" title=\"Copy this URL\">https://connect.northwind.net/v1/booking/1361444</span>"
            + "</summary>",
            html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_marks_status_lines_with_the_codebase_status_emoji()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // Same glyphs the /Developer/Log grid uses (StringExtensions.PrettifyDescription), so a log
        // reads the same way as the row it was opened from.
        Assert.Contains("<div class=\"l c5\"><span class=\"se\">⛔</span> HTTPS/1.1 504 Gateway Time-out</div>", html, StringComparison.Ordinal);
        Assert.Contains("<div class=\"l c2\"><span class=\"se\">✅</span> HTTPS/1.1 200 OK</div>", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(100, "ℹ️", "c1")]
    [InlineData(200, "✅", "c2")]
    [InlineData(201, "🟢", "c2")]
    [InlineData(302, "⛓️‍💥", "c3")]
    [InlineData(403, "⚠️", "c4")]
    [InlineData(502, "⛔", "c5")]
    public void Render_maps_each_status_class_to_its_emoji(int code, string emoji, string cssClass)
    {
        var log = SampleLogs.TwoTransactions.Replace("HTTPS/1.1 504 Gateway Time-out", $"HTTPS/1.1 {code} Something", StringComparison.Ordinal);
        var html = LogHtmlRenderer.Render(log);

        Assert.Contains($"<div class=\"l {cssClass}\"><span class=\"se\">{emoji}</span> HTTPS/1.1 {code} Something</div>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_gives_the_url_line_a_copy_icon_too()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // Same affordance as a header line; the script copies the URL alone, without the method or "~".
        Assert.Contains("</span><button type=\"button\" class=\"hc i-copy\" title=\"Copy URL\"></button></div>", html, StringComparison.Ordinal);
        Assert.Contains("<div class=\"l hdr\"><span class=\"mt\">[", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_separates_the_date_from_the_time_with_the_house_glyph()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // U+28FF — the full braille cell, two dots wide by four high — with one space either side.
        Assert.Contains("2026-07-27<span class=\"ts\"> ⣿ </span>12:37:00.452", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_leaves_an_unexpected_time_line_alone()
    {
        // Only a clean "<date> <time>" pair is split; the separator is a reading aid, not a reformat.
        var log = SampleLogs.TwoTransactions.Replace("2026-07-27 12:37:00.452", "no timestamp here at all", StringComparison.Ordinal);
        var html = LogHtmlRenderer.Render(log);

        Assert.Contains(">no timestamp here at all</div>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_badges_the_proxy_marker_on_a_url()
    {
        var log = SampleLogs.TwoTransactions.Replace("[PATCH]  https://", "[PATCH]  ~ https://", StringComparison.Ordinal);
        var html = LogHtmlRenderer.Render(log);

        // High-contrast badge rather than a muted tilde: whether a call went through relay proxy changes
        // how everything below it reads.
        Assert.Contains("<span class=\"px\">~</span> ", html, StringComparison.Ordinal);
        Assert.Contains(".px{color:var(--bg);background:var(--warn)", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<span class=\"mu\">~</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_splits_header_names_from_values()
    {
        // The COLUMN-ALIGNED shape. No writer emits it any more, so this fixture is now the
        // only thing holding the legacy branch honest — captures in this shape are still on disk and
        // still opened.
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        Assert.Contains("<span class=\"hn\">Accept</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"hn\">X-API-Key</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"hv\">application/json</span>", html, StringComparison.Ordinal);
    }

    /// <summary>
    /// A capture whose <c>Headers:</c> section uses the colon shape every writer emits now.
    /// <c>Date</c> carries a value full of colons — the case the name scan must not split on.
    /// </summary>
    private const string ColonFormRequest = """
##################### Request #####################

Url:
================
[POST] https://api.example.com/v1/book

Headers:
================
Content-Type: application/json
Date: Mon, 01 Jan 2026 00:00:00 GMT

Body:
================
⸨
{"id":1}
⸩

""";

    [Fact]
    public void Render_splits_colon_form_header_names_from_values()
    {
        var html = LogHtmlRenderer.Render(ColonFormRequest);

        // The colon belongs to the SEPARATOR, not to the name. LogHtmlScript's copy buttons
        // build "Name:Value" out of these two spans, so a colon left inside .hn pastes
        // "Content-Type::application/json" — a header nothing will accept.
        Assert.Contains("<span class=\"hn\">Content-Type</span>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<span class=\"hn\">Content-Type:</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"hv\">application/json</span>", html, StringComparison.Ordinal);

        // A value that is mostly colons must not be split at the first one.
        Assert.Contains("<span class=\"hn\">Date</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"hv\">Mon, 01 Jan 2026 00:00:00 GMT</span>", html, StringComparison.Ordinal);
    }

    /// <summary>
    /// A colon-shape capture whose last header value is wrapped onto an indented line of its own.
    /// </summary>
    private const string WrappedValueRequest = """
##################### Request #####################

Url:
================
[POST] https://api.example.com/v1/book

Headers:
================
Content-Type: application/json
Authorization: Bearer abc
    def

Body:
================
⸨
{"id":1}
⸩

""";

    [Fact]
    public void Render_aligns_colon_form_header_values_into_a_column()
    {
        var html = LogHtmlRenderer.Render(ColonFormRequest);

        // The section is a table again. Writers stopped padding names to a common width
        // — right on disk, where the
        // offset had made the same header land at a different column in every capture, but it left the
        // viewer showing a ragged list. The column is measured at render time now, over this section
        // alone: "Content-Type:" is the widest of the two, so it keeps the one space it was written
        // with, and "Date:" is padded out to meet it.
        Assert.Contains("<span class=\"hn\">Content-Type</span>: <span class=\"hv\">", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"hn\">Date</span>:" + new string(' ', 9) + "<span class=\"hv\">", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_realigns_column_form_headers_onto_the_same_rule()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.NewFormatWithTransmit);

        // The legacy shape arrives aligned already — but to the widest name of the capture it was
        // written from, which is not the widest name still in the section once masking, or a trimmed
        // fixture, has been through it. Re-measuring puts both shapes on one rule; this one gets three
        // spaces rather than one because it has no colon, so the gap is all that separates a name from
        // its value.
        Assert.Contains("<span class=\"hn\">X-API-Key</span>   <span class=\"hv\">***</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"hn\">Accept</span>      <span class=\"hv\">application/json</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_continues_a_wrapped_header_value_at_the_value_column()
    {
        var html = LogHtmlRenderer.Render(WrappedValueRequest);

        // "Authorization:" is 14 wide and takes the one-space gap, so the values sit at column 15. The
        // continuation goes there too rather than keeping the writer's own indent — a wrapped value
        // that starts in a column of its own is the one thing that would still break the table.
        Assert.Contains("<span class=\"hn\">Authorization</span>: <span class=\"hv\">Bearer abc</span>", html, StringComparison.Ordinal);
        Assert.Contains("<div class=\"l hv\">" + new string(' ', 15) + "def</div>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_keeps_the_bearer_token_intact()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // Deliberately unmasked: on a developer-only view the token is usually the thing being debugged.
        Assert.Contains("eyJ0eXAiOiJKV1QiLCJhbGciOiJSUzI1NiJ9", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_highlights_json_keys_and_literals()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        Assert.Contains("<span class=\"jk\">&quot;bookingId&quot;</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"js\">&quot;CONFIRMED&quot;</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"jn\">128.50</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"jl\">false</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"jl\">null</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_highlights_xml_tags_attributes_and_comments()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.SoapTransaction);

        Assert.Contains("<span class=\"xt\">soap:Envelope</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"xa\">origin</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"xv\">&quot;THR&quot;</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"xc\">&lt;!-- one way --&gt;</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_colours_the_separators_in_a_form_urlencoded_body()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.FormAndQuery);

        // '=' and '&' each get their own colour, distinct from the names and the values.
        Assert.Contains("<span class=\"qk\">officeId</span><span class=\"qe\">=</span><span class=\"qv\">OFFICE-01</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"qs\">&amp;</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"qv\">sample%40example.com</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_colours_a_query_string_on_the_url_line()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.FormAndQuery);

        // Nested inside .ur so the underline still runs the whole URL. The title came with making the
        // URL text itself click-to-copy, and every .ur carries it.
        Assert.Contains("<span class=\"ur\" title=\"Copy this URL\">https://connect.northwind.net/v1/orders<span class=\"qs\">?</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"qk\">page</span><span class=\"qe\">=</span><span class=\"qv\">1</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"qk\">status</span><span class=\"qe\">=</span><span class=\"qv\">TICKETED</span>", html, StringComparison.Ordinal);

        // A valueless flag is still a name, not a stray value.
        Assert.Contains("<span class=\"qk\">debug</span>", html, StringComparison.Ordinal);

        // Same treatment inside the cURL command's target URL — usually the argument you are reading.
        Assert.Contains("<span class=\"cs\">&quot;https://connect.northwind.net/v1/orders<span class=\"qs\">?</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_does_not_mistake_a_token_for_a_form_body()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // A JWT has no whitespace and ends in '=' padding, so "has '=' and no spaces" alone would colour
        // it as a form. The field-name test is what excludes it.
        Assert.DoesNotContain("<span class=\"qk\">eyJ", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_highlights_the_curl_command_and_its_flags()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        Assert.Contains("<span class=\"cc\">curl</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"cf\">-X</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"cf\">--max-time</span>", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a log at all")]
    public void Render_never_throws_on_trivial_input(string text)
    {
        var html = LogHtmlRenderer.Render(text);

        Assert.StartsWith("<!DOCTYPE html>", html, StringComparison.Ordinal);
        Assert.EndsWith("</html>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_survives_a_truncated_json_body()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.Truncated);

        // The unterminated body takes the rest of the block rather than being dropped.
        Assert.Contains("&quot;Espinas&quot;", html, StringComparison.Ordinal);
        Assert.EndsWith("</html>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_survives_malformed_xml()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.MalformedXml);

        // A bare '&' and an unterminated tag: both reach the output, escaped, without throwing.
        Assert.Contains("Bed &amp; Breakfast", html, StringComparison.Ordinal);
        Assert.Contains("unterminated", html, StringComparison.Ordinal);
        Assert.EndsWith("</html>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_leaves_non_ascii_text_readable()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // Not numeric entities — the page declares UTF-8, so Persian payloads stay legible.
        Assert.Contains("تهران", html, StringComparison.Ordinal);
        Assert.Contains("اتاق دو تخته", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_is_self_contained()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // One inline <style> and one inline <script> (clipboard only). The page's only <link> is the
        // favicon, and it is a data: URI, so it fetches nothing either.
        Assert.Equal(1, Count(html, "<link"));
        Assert.Contains("<link rel=\"icon\" href=\"data:image/svg+xml;base64,", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<link rel=\"stylesheet\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("src=", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("http-equiv", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<style>", html, StringComparison.Ordinal);
        Assert.Contains("<script>", html, StringComparison.Ordinal);
        Assert.Contains("prefers-color-scheme:dark", html, StringComparison.Ordinal);

        // "Self-contained" now carries exactly one conditional exception, and this pins it to one: the
        // Persian face declared in the page's own stylesheet, which unicode-range keeps unfetched unless
        // the capture actually renders Persian. Every other off-box URL sits in a data-href, inert until
        // the script acts on it. A second url(https://…) here would be a page that phones home on load.
        Assert.Equal(1, Count(html, "url(https://"));
        Assert.Contains(
            "url(https://cdn.jsdelivr.net/gh/rastikerdar/vazir-code-font/dist/Vazir-Code.woff2) format(\"woff2\")",
            html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_puts_copy_and_save_on_payload_panels_only()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // 4 panels (1 cURL + 3 bodies), three controls each: copy, save, and the per-panel fold added
        // when payloads became collapsible trees. All three scope themselves with data-target=".bc",
        // which is why the total is 12 and not 8 — asserted as its parts so the number stays explained.
        Assert.Equal(4, Count(html, "data-act=\"copy\""));
        Assert.Equal(4, Count(html, "data-act=\"save\""));
        Assert.Equal(12, Count(html, "data-target=\".bc\""));

        // Never at block level: a block's innerText necessarily drags in the section labels and the
        // nested panels' summaries — "Body:", "copy", "save" — because innerText reads what is rendered.
        Assert.DoesNotContain("data-target=\".bb\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_never_opens_a_button_immediately_inside_the_copied_element()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // .bc holds nothing but the payload. If a button ever moved inside it, its caption would land
        // in the clipboard — which is exactly the defect the block-level actions had.
        foreach (var start in Occurrences(html, "<div class=\"bc\">"))
            Assert.DoesNotContain("<button", html[start..(start + "<div class=\"bc\">".Length + 40)], StringComparison.Ordinal);
    }

    [Fact]
    public void Render_names_each_downloadable_panel_after_the_call_it_came_from()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        Assert.Contains("data-file=\"Northwind-398-Confirm-request-curl\"", html, StringComparison.Ordinal);
        Assert.Contains("data-file=\"Northwind-398-Confirm-request-body\"", html, StringComparison.Ordinal);
        Assert.Contains("data-file=\"Northwind-398-Confirm-response-body\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_saves_each_payload_under_the_extension_its_shape_deserves()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // The 504 response is an HTML error page, the other bodies are JSON, and a cURL command is a
        // shell one-liner whatever the payload was.
        Assert.Contains("data-ext=\"htm\"", html, StringComparison.Ordinal);
        Assert.Contains("data-ext=\"json\"", html, StringComparison.Ordinal);
        Assert.Contains("data-ext=\"txt\" title=\"Save as .txt\"", html, StringComparison.Ordinal);

        // Only the save button carries it; copy has no filename to derive.
        Assert.Equal(Count(html, "data-act=\"save\""), Count(html, "data-ext=\""));
    }

    [Theory]
    [InlineData("{\"a\":1}", "json")]
    [InlineData("[1,2]", "json")]
    [InlineData("<?xml version=\"1.0\"?><Root/>", "xml")]
    [InlineData("<soap:Fault xmlns:soap=\"x\"><f/></soap:Fault>", "xml")]
    [InlineData("<html><body>x</body></html>", "htm")]
    [InlineData("<!DOCTYPE html>\n<html><body>x</body></html>", "htm")]
    [InlineData("a=1&b=2", "txt")]
    [InlineData("just some text", "txt")]
    public void Render_picks_the_save_extension_from_the_payload_shape(string body, string extension)
    {
        var log = SampleLogs.TwoTransactions.Replace(
            "{\"status\":\"confirmed\",\"remark\":\"اتاق دو تخته\",\"adults\":2,\"refundable\":true,\"note\":null}",
            body, StringComparison.Ordinal);

        var html = LogHtmlRenderer.Render(log);

        Assert.Contains($"data-file=\"Northwind-398-Confirm-request-body\" data-ext=\"{extension}\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_puts_a_copy_icon_on_every_header_and_url_line()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        var headerNames = Count(html, "<span class=\"hn\">");
        var urlLines = Count(html, "<div class=\"l hdr\"><span class=\"mt\">[");
        var headerSections = Count(html, "data-act=\"headers\"");
        Assert.True(headerNames > 0 && urlLines > 0, "fixture should contain header and Url lines");

        // Exactly one icon-only copy button per copyable line, plus one per Headers section — and none
        // on a status line, which has no name/value split and is already summarised on the block header,
        // nor in a request summary, where a <button> is a disallowed descendant of <summary>.
        Assert.Equal(headerNames + urlLines + headerSections,
            Count(html, "class=\"hc i-copy\""));

        // The summary keeps the affordance without the element: its URL text is click-to-copy.
        Assert.DoesNotContain("class=\"hc i-copy\" title=\"Copy URL\"></button></summary>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_folds_a_whole_transaction_from_its_action_banner()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // Two banners, so two sections — and the blocks are the banner's CHILDREN, not its siblings,
        // which is the whole point: folding the pill takes the request and the response with it.
        Assert.Equal(2, Count(html, "<details class=\"ac\" open><summary class=\"as\">"));
        Assert.Equal(2, Count(html, "<div class=\"aa\">"));

        // Both banners read "Action: [Confirm]", so the ordinal is the only thing telling the collapsed
        // pills apart — and it leads the row, in its own box, so the numbers line up into a column
        // rather than sitting at the ragged right edge of whatever the action happens to be called.
        Assert.Contains("<span class=\"an\">#1</span><span class=\"ab\">Action: [Confirm]</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"an\">#2</span><span class=\"ab\">Action: [Confirm]</span>", html, StringComparison.Ordinal);

        var section = html.IndexOf("<div class=\"aa\">", StringComparison.Ordinal);
        var block = html.IndexOf("<details class=\"bk", StringComparison.Ordinal);
        Assert.True(section > 0 && section < block, "the first block must open inside the first action section");

        // The banner is no longer a bare <div>; nothing should still be emitting one.
        Assert.DoesNotContain("<div class=\"ab\">", html, StringComparison.Ordinal);
        Assert.Equal(Count(html, "<details class="), Count(html, "</details>"));
    }

    [Fact]
    public void Render_watermarks_each_block_with_the_side_it_is()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // One per block, opening its body — a payload runs for screens at a time and the summary that
        // named it is long gone by the middle of one.
        Assert.Equal(Count(html, "<details class=\"bk rq\""), Count(html, "<div class=\"bb\"><span class=\"bl\">Request</span>"));
        Assert.Equal(Count(html, "<details class=\"bk rs"), Count(html, "<div class=\"bb\"><span class=\"bl\">Response</span>"));

        // Sticky in both axes so it rides its own block down and stays against the viewport edge once
        // an unwrapped payload has widened the page; float + height:0 so it indents nothing. The margin
        // is where it rests while still in flow, top/right where it parks once stuck — two resting
        // places, so both need spacing or it grazes the block's corner in one of them.
        Assert.Contains(".bl{position:sticky;top:64px;right:14px;float:right;height:0;z-index:1;margin:12px 6px 0 0;", html, StringComparison.Ordinal);

        // z-index is the difference between working and not: .bd is position:relative and a later
        // sibling, so at the default `auto` the Body panel paints straight over the watermark.
        Assert.Contains("z-index:1;", html, StringComparison.Ordinal);

        // Big enough to read past a wall of markup, faint enough to stay behind it, and never in the
        // way of selecting the text it crosses.
        Assert.Contains("font-size:26px;letter-spacing:.16em;text-transform:uppercase;", html, StringComparison.Ordinal);
        Assert.Contains("opacity:.28;pointer-events:none;", html, StringComparison.Ordinal);

        // It is not part of the payload — the copy buttons read .bc, so every watermark has to open a
        // .bb and none may sit anywhere else.
        Assert.Equal(Count(html, "<span class=\"bl\">"), Count(html, "<div class=\"bb\"><span class=\"bl\">"));
    }

    [Fact]
    public void Render_numbers_the_action_pills_in_document_order()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        Assert.Equal(Count(html, "<summary class=\"as\">"), Count(html, "<span class=\"an\">#"));
        Assert.True(html.IndexOf("\">#1</span>", StringComparison.Ordinal)
                  < html.IndexOf("\">#2</span>", StringComparison.Ordinal),
            "ordinals must run in document order");
    }

    [Fact]
    public void Render_offers_a_fold_control_for_the_whole_log_and_for_each_payload()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // One in the toolbar scoped to the log...
        Assert.Equal(1, Count(html, "data-act=\"fold\" data-target=\".doc\""));

        // ...captioned for what the FIRST press will do. A tree always emits its deeper nodes folded,
        // so that press expands — a button reading "collapse all" that expands is the one behaviour
        // this control must not have.
        Assert.Contains("class=\"tbtn i-expand\" data-act=\"fold\"", html, StringComparison.Ordinal);
        Assert.Contains(">expand all</button>", html, StringComparison.Ordinal);

        // The renderer cannot know how much of a payload came out folded, so each button re-captions
        // itself from its own scope on load — and drops out entirely when it has nothing to fold.
        Assert.Contains("document.querySelectorAll('[data-act=\"fold\"]').forEach", html, StringComparison.Ordinal);
        Assert.Contains("if(!all.length){btn.remove();return;}", html, StringComparison.Ordinal);

        // ...and one per payload panel, beside that panel's copy and save.
        Assert.Equal(Count(html, "data-act=\"save\""), Count(html, "data-act=\"fold\" data-target=\".bc\""));

        // Fold comes first: copy and save read innerText, and this is what decides how much that is.
        var fold = html.IndexOf("data-act=\"fold\" data-target=\".bc\"", StringComparison.Ordinal);
        Assert.True(fold > 0 && fold < html.IndexOf("data-act=\"copy\"", StringComparison.Ordinal),
            "the fold button must precede copy in the action group");

        // Dispatched before the class branches, so neither flavour falls into a copy path.
        Assert.Contains("if(btn.dataset.act==='fold'){fold(btn);return;}", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_offers_one_copy_for_a_whole_headers_section()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // On the label, because the header lines are its siblings rather than its children — there is
        // no section container for the button to hang on.
        Assert.Contains(
            "<div class=\"l lb\">Headers:<button type=\"button\" class=\"hc i-copy\" data-act=\"headers\"",
            html, StringComparison.Ordinal);

        // Only Headers gets one; Url:, Time: and the rest are single lines or own a panel.
        Assert.Equal(Count(html, "<div class=\"l lb\">Headers:"), Count(html, "data-act=\"headers\""));

        // The aggregate uses the same "Name:Value" form as the per-line button, so a section pastes
        // exactly as a single header does — no space after the colon, because the gap between name and
        // value on screen is column alignment and would otherwise ride along into the pasted value.
        Assert.Contains("out.push(name.textContent+':'+(value?value.textContent:''));", html, StringComparison.Ordinal);
        Assert.Contains("return name.textContent+':'+(value?value.textContent:'');", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_makes_the_url_text_itself_copyable()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        Assert.Contains("<span class=\"ur\" title=\"Copy this URL\">", html, StringComparison.Ordinal);

        // It has to READ as a link and take a link's pointer, since clicking it is what copies. Asserted
        // as the three properties that carry that rather than as the whole rule verbatim, which broke on
        // a purely cosmetic change to it.
        Assert.Contains(".ur{color:var(--url);", html, StringComparison.Ordinal);
        Assert.Contains("cursor:pointer}", html, StringComparison.Ordinal);

        // Marked by a dashed border, not a text-decoration: a decoration is drawn through the descenders,
        // and a URL is the one string on the page that has to be transcribed exactly. The negative is
        // scoped to declarations — the stylesheet's own comments ship with it and may say the word.
        Assert.Contains("border-bottom:1px dashed;padding-bottom:5px", html, StringComparison.Ordinal);
        Assert.DoesNotContain("text-decoration:underline;", html, StringComparison.Ordinal);
        Assert.DoesNotContain(";text-decoration:underline", html, StringComparison.Ordinal);

        // Handled ahead of the buttons: a .ur inside a <summary> would otherwise reach the <details>
        // and toggle the block instead of copying.
        var urlBranch = html.IndexOf("var url=target.closest('.ur');", StringComparison.Ordinal);
        var buttonLookup = html.IndexOf("var btn=target.closest('.hc, .cp, button.tbtn');", StringComparison.Ordinal);
        Assert.True(urlBranch > 0 && urlBranch < buttonLookup, "the .ur branch must come before the button lookup");

        // Tinted rather than relabelled — a caption swap would overwrite the text just copied.
        Assert.Contains("function mark(el,ok){", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_wraps_payloads_by_default_and_offers_no_wrap_instead()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // Wrapping is the default. Per-panel horizontal scrolling was tried as the default and is
        // worse: a scrollbar per payload, each at its own offset, with long values parked off-screen.
        Assert.Contains(".bc{white-space:pre-wrap;overflow-wrap:anywhere;min-height:1.55em}", html, StringComparison.Ordinal);
        Assert.Contains(".nl{white-space:pre-wrap;overflow-wrap:anywhere;padding-left:2ch}", html, StringComparison.Ordinal);

        // No scroll container anywhere in a block: unwrapped payloads widen the document and the PAGE
        // scrolls, one scrollbar where a browser always puts it, rather than one per panel to hunt for.
        Assert.DoesNotContain("overflow-x:auto", html, StringComparison.Ordinal);

        // The toggle switches the whole page, never one panel — half wrapped and half scrolling is
        // worse than either.
        Assert.Contains("data-act=\"wrap\"", html, StringComparison.Ordinal);
        Assert.Contains(">wrap: on</button>", html, StringComparison.Ordinal);
        Assert.Contains(":root[data-wrap=\"off\"] .bc,:root[data-wrap=\"off\"] .nl,", html, StringComparison.Ordinal);
        Assert.Contains("details.nd>summary{white-space:pre;overflow-wrap:normal}", html, StringComparison.Ordinal);

        // Unwrapped, the boxes have to grow with the content or scrolling right leaves the payload on
        // the bare page with its panel ending behind it...
        Assert.Contains(":root[data-wrap=\"off\"] .doc{width:max-content;min-width:100%}", html, StringComparison.Ordinal);

        // ...and the two things anchored to a right edge have to be given back, or widening the page
        // parks them off-screen: the toolbar's controls and each panel's hover actions.
        Assert.Contains(":root[data-wrap=\"off\"] .tb{left:0;max-width:100vw}", html, StringComparison.Ordinal);
        // align-items is not optional next to that height:0 — .acts is a flex row, so the default
        // `stretch` sizes the buttons to the zero-height box and flattens them.
        Assert.Contains(
            ":root[data-wrap=\"off\"] .acts{position:sticky;float:right;top:5px;right:6px;height:0;align-items:flex-start}",
            html, StringComparison.Ordinal);

        // Restored in <head>, like the theme: applying it after paint would reflow every payload.
        Assert.Contains("if(localStorage.getItem('restapi-log-wrap')==='off')document.documentElement.dataset.wrap='off';",
            html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_offers_the_raw_log_from_a_toolbar_and_embeds_it_verbatim()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // An anchor ahead of the copy button. It navigates in place — no target="_blank" — while
        // ctrl-click still opens a tab. The href is filled in at runtime: "?raw=1" when served, a blob
        // on a file:// copy.
        Assert.Contains("<a class=\"tbtn i-open\" data-act=\"openraw\" title=", html, StringComparison.Ordinal);
        Assert.DoesNotContain("target=\"_blank\"", html, StringComparison.Ordinal);
        Assert.True(html.IndexOf("data-act=\"openraw\"", StringComparison.Ordinal)
                  < html.IndexOf("data-act=\"copyraw\"", StringComparison.Ordinal),
            "\"open as raw\" must come before \"copy as raw\"");

        Assert.Contains("data-act=\"copyraw\"", html, StringComparison.Ordinal);
        Assert.Contains("data-act=\"saveraw\"", html, StringComparison.Ordinal);

        // The click handler must match "button.tbtn", never ".tbtn": the open link is an <a>, and
        // catching it here would preventDefault() its navigation and then treat it as a copy.
        Assert.Contains("closest('.hc, .cp, button.tbtn')", html, StringComparison.Ordinal);
        Assert.DoesNotContain("closest('.hc, .cp, .tbtn')", html, StringComparison.Ordinal);
        // The whole-file name carries the opening action, so saved captures sort by what the call did.
        Assert.Contains("data-file=\"Northwind-398-Confirm\"", html, StringComparison.Ordinal);

        // The embedded payload must be the untouched source, byte for byte, once inflated.
        Assert.Equal(SampleLogs.TwoTransactions, DecodeRaw(html));

        // The plain-base64 attribute is gone rather than kept alongside. A page still carrying it
        // would be read by nothing — the script looks only at data-rawz — while paying for it twice.
        Assert.DoesNotContain(" data-raw=\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_gzips_the_embedded_log_rather_than_carrying_plain_base64()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);
        var encoded = Attribute(html, "data-rawz");

        // The whole point: the attribute has to cost a fraction of what plain base64 did, or the extra
        // decode step buys nothing. A 224 KB production capture measured 9%; this fixture is 2.5 KB, so
        // gzip's header and its cold window make it far less dramatic — hence a direction, not a ratio.
        var plain = Convert.ToBase64String(Encoding.UTF8.GetBytes(SampleLogs.TwoTransactions)).Length;
        Assert.True(encoded.Length < plain / 2,
            $"embedded log is {encoded.Length} chars against {plain} for plain base64 — compression is not happening");

        // gzip specifically, and asserted on the bytes rather than on the call: the browser side names
        // the format, and 'gzip' is the only one of the three JS accepts that pairs with GZipStream —
        // 'deflate' is ZLibStream and 'deflate-raw' is DeflateStream. Either mismatch compiles, ships,
        // and then throws in the browser and nowhere else. 1f 8b is the gzip magic number.
        var magic = Convert.FromBase64String(encoded);
        Assert.Equal(0x1f, magic[0]);
        Assert.Equal(0x8b, magic[1]);
        Assert.Contains("new DecompressionStream('gzip')", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_inflates_the_embedded_log_at_load_so_copy_stays_inside_the_click()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // Inflating is async; execCommand('copy') is not, and on plain http it is the only clipboard
        // path there is — it has to run in the click's own task, so the inflate cannot sit in front of
        // it. It runs once at load instead, and the handler reads what it left behind.
        Assert.Contains("var RAWREADY=(function(){", html, StringComparison.Ordinal);
        Assert.Contains("if(RAW!==null){fn(RAW);return;}", html, StringComparison.Ordinal);
        Assert.Contains("rawThen(function(t){run(btn,t,btn.dataset.file);})", html, StringComparison.Ordinal);

        // A browser without the API, or an attribute that will not inflate, drops the two buttons that
        // depend on it. "open as raw" is not in that list because on a served page it uses ?raw=1.
        Assert.Contains("typeof DecompressionStream!=='function'", html, StringComparison.Ordinal);
        Assert.Contains("[data-act=\"copyraw\"],[data-act=\"saveraw\"]", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_drops_the_embed_when_the_capture_will_not_compress()
    {
        // The budget moved onto the encoded attribute, which is the only place it costs anything — so
        // the case that now decides it is a capture that does not compress, not simply a long one.
        // Seeded, so a failure is reproducible; 64 symbols is 6 bits of entropy per 8-bit character,
        // which is about as incompressible as a capture gets (a body that is mostly base64 attachment).
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
        var random = new Random(20260809);
        var noise = new char[3_000_000];

        for (var i = 0; i < noise.Length; i++)
            noise[i] = alphabet[random.Next(alphabet.Length)];

        var html = LogHtmlRenderer.Render(new string(noise));

        Assert.DoesNotContain("data-rawz=\"", html, StringComparison.Ordinal);

        // The buttons go with it — all three, the open link included, since a file:// copy would have
        // nothing for it to point at either. Matched on the toolbar markup rather than on the bare
        // attribute: the script carries the same three names in its own selectors, so a DoesNotContain
        // on data-act alone finds 'a[data-act="openraw"]' in the script and fails on every capture.
        Assert.DoesNotContain("<a class=\"tbtn i-open\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"tbtn i-copy\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"tbtn i-save\"", html, StringComparison.Ordinal);

        // The theme picker stays: it never depended on the embed.
        Assert.Contains("class=\"thm\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_offers_the_named_themes_and_defaults_to_following_the_os()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        Assert.Contains("<select class=\"thm\"", html, StringComparison.Ordinal);

        // Auto first and ungrouped, then a Dark group, then a Light group — the <optgroup> is what draws
        // the separator, and each group is alphabetical.
        Assert.Contains("<option value=\"\">Auto (system)</option><optgroup label=\"Dark\">", html, StringComparison.Ordinal);
        Assert.Contains("</optgroup><optgroup label=\"Light\">", html, StringComparison.Ordinal);
        Assert.EndsWith("</optgroup>", html[..(html.IndexOf("</select>", StringComparison.Ordinal))], StringComparison.Ordinal);

        var dark = html[html.IndexOf("<optgroup label=\"Dark\"", StringComparison.Ordinal)..html.IndexOf("<optgroup label=\"Light\"", StringComparison.Ordinal)];
        Assert.True(dark.IndexOf("Dracula Pro", StringComparison.Ordinal) < dark.IndexOf("Electron", StringComparison.Ordinal),
            "dark themes should be alphabetical");

        foreach (var theme in new[] { "vscode-dark", "one-dark-pro", "electron", "vim-deep-dark",
                                      "black", "code-plus-dark-brown",
                                      "vscode-light", "catppuccin-latte", "vim-light-hard",
                                      "tranquility-base-light", "autolisp", "base4tone-classic-l-light" })
        {
            Assert.Contains($"<option value=\"{theme}\">", html, StringComparison.Ordinal);
            Assert.Contains($":root[data-theme=\"{theme}\"]", html, StringComparison.Ordinal);
        }

        // Retired on request — neither the option nor its palette may linger.
        foreach (var gone in new[] { "nord", "dracula-pro", "vs2017-light-cpp", "earthbound-threed",
                                     "earthbound-cave", "vs-blue", "vim-light-soft", "bluloco-light" })
        {
            Assert.DoesNotContain($"data-theme=\"{gone}\"", html, StringComparison.Ordinal);
            Assert.DoesNotContain($"value=\"{gone}\"", html, StringComparison.Ordinal);
        }

        // Auto stays the default: no data-theme is written, so the prefers-color-scheme block governs.
        Assert.Contains("prefers-color-scheme:dark", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<html lang=\"en\" data-theme", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_restores_a_stored_theme_and_font_before_the_first_paint()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // The restore script must be in <head>; running it at the end of <body> would paint the
        // default palette and font first and then visibly repaint.
        var head = html[..html.IndexOf("</head>", StringComparison.Ordinal)];
        Assert.Contains("restapi-log-theme", head, StringComparison.Ordinal);
        Assert.Contains("restapi-log-font", head, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_offers_a_font_picker_that_costs_nothing_until_a_web_font_is_chosen()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        Assert.Contains("<select class=\"fnt\"", html, StringComparison.Ordinal);

        // Cascadia Code is preselected, and the stylesheet's fallback is the same stack, so the dropdown
        // and the rendered face agree on the first paint with no script involved.
        Assert.Contains("<option value=\"cascadia-code\" data-stack=\"&quot;Cascadia Code&quot;,Consolas,monospace\" data-href=\"\" selected>", html, StringComparison.Ordinal);
        Assert.Contains("font-family:\"Vazir Code\",var(--mono,\"Cascadia Code\",Consolas,", html, StringComparison.Ordinal);
        Assert.Equal(1, Count(html, " selected>"));

        // Local-only faces carry no href, so no request. The last five are that way because no CDN
        // stylesheet exists for them — commercial, shareware, or Apple's — not because they are system
        // fonts, and a guessed URL would fail indistinguishably from the font not being installed.
        foreach (var local in new[] { "cascadia-code", "consolas", "lucida", "fantasque",
                                      "monaco", "operator", "everson" })
            Assert.Contains($"<option value=\"{local}\" data-stack=\"", html, StringComparison.Ordinal);

        foreach (var local in new[] { "Monaco (local)", "Operator Mono (local)", "Everson Mono (local)" })
            Assert.Contains(local, html, StringComparison.Ordinal);

        // These two look unavailable and are not: Input is served from the designer's own site with
        // CORS on its .woff files, and Liberation is open-licensed so a rehost is legitimate.
        Assert.Contains("data-href=\"https://input.djr.com/css/fonts.css\"", html, StringComparison.Ordinal);
        Assert.Contains("data-href=\"https://fonts.cdnfonts.com/css/liberation-mono\"", html, StringComparison.Ordinal);

        // Sudo was dropped; Hack replaced it and resolves from jsDelivr.
        Assert.DoesNotContain("Sudo", html, StringComparison.Ordinal);
        Assert.Contains("data-href=\"https://cdn.jsdelivr.net/npm/hack-font@3.3.0/build/web/hack.css\"", html, StringComparison.Ordinal);

        // Web fonts carry an href but the page never links one itself — the script injects on selection.
        Assert.Contains("data-href=\"https://fonts.googleapis.com/css2?family=Google+Sans+Code", html, StringComparison.Ordinal);

        // Recursive is a variable family spanning sans and mono; without the MONO axis pinned the picker
        // would quietly serve a proportional face, which is the one bug this entry can have.
        Assert.Contains("family=Recursive:MONO,wght@1,400;1,700", html, StringComparison.Ordinal);

        // Droid Sans Mono is retired from the Google Fonts catalogue but still served, at one weight —
        // a wght axis on this URL is what would break it.
        Assert.Contains("data-href=\"https://fonts.googleapis.com/css2?family=Droid+Sans+Mono&amp;display=swap\"", html, StringComparison.Ordinal);

        // Dropped from the picker in favour of the faces below.
        foreach (var gone in new[] { "Cascadia Mono", "Fira Code", "Ubuntu Mono", "Courier New (web)", "Vazir Code (web)" })
            Assert.DoesNotContain(gone, html, StringComparison.Ordinal);

        // The page links no stylesheet of its own — the script injects one on selection. Asserted on
        // rel="stylesheet" rather than on "<link", because the favicon is a <link> and always present.
        Assert.DoesNotContain("<link rel=\"stylesheet\"", html, StringComparison.OrdinalIgnoreCase);

        // The stack is applied through --mono, so an unselected font leaves the default in place.
        Assert.Contains("var(--mono,", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_covers_persian_from_one_face_whatever_the_picker_says()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // Vazir Code is declared in the page's own stylesheet and leads every stack, so a Persian hotel
        // or city name in a payload is never handed to whatever proportional face the OS falls back to.
        Assert.Contains("@font-face{font-family:\"Vazir Code\"", html, StringComparison.Ordinal);
        Assert.Contains("dist/Vazir-Code.woff2) format(\"woff2\")", html, StringComparison.Ordinal);
        Assert.Contains(".doc{font-family:\"Vazir Code\",var(--mono,", html, StringComparison.Ordinal);

        // unicode-range is what keeps it free: a browser fetches a face only for codepoints the page
        // actually renders, so a capture with no Persian in it never asks for the file. Without this
        // the page would pay a request on every load, which is exactly what the picker avoids.
        Assert.Contains("unicode-range:U+0600-06FF", html, StringComparison.Ordinal);

        // Coverage, not a choice — so it is not in the dropdown.
        Assert.DoesNotContain("value=\"vazircode\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_uses_embedded_icons_rather_than_font_glyphs_for_the_markers()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // "[+]" / "[-]" as base64 SVG masks — no dependence on what the viewer has installed.
        Assert.Contains("mask-image:url(data:image/svg+xml;base64,", html, StringComparison.Ordinal);
        Assert.DoesNotContain("\\25be", html, StringComparison.Ordinal);
        Assert.DoesNotContain("\\25b8", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_folds_the_curl_panel_but_opens_body_panels()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // cURL duplicates the headers and body shown above it, so it starts closed.
        Assert.Contains("<details class=\"pn\"><summary><span class=\"lb\">cURL:</span>", html, StringComparison.Ordinal);
        Assert.Contains("<details class=\"pn\" open><summary><span class=\"lb\">Body:</span>", html, StringComparison.Ordinal);
        Assert.Equal(1, Count(html, "<details class=\"pn\"><summary>"));
    }

    [Fact]
    public void Render_beautifies_a_minified_json_body_into_foldable_nodes()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // The source body is one long line; each member comes back on its own indented line.
        Assert.Contains("<div class=\"nl\">  <span class=\"jk\">&quot;bookingId&quot;</span><span class=\"jp\">:</span> <span class=\"jn\">1361444</span>", html, StringComparison.Ordinal);

        // A nested object becomes its own <details>, and the collapsed hint carries the member count.
        Assert.Contains("<span class=\"jk\">&quot;hotel&quot;</span><span class=\"jp\">:</span> <span class=\"jp\">{</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"cl\"><span class=\"mu\">…5</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"cl\"><span class=\"mu\">…2</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_beautifies_xml_into_foldable_nodes()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.SoapTransaction);

        Assert.Contains("<details class=\"nd\" open><summary>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"xt\">soap:Envelope</span>", html, StringComparison.Ordinal);

        // The folded-state hint is the element's own close tag.
        Assert.Contains("<span class=\"xp\">&lt;/</span><span class=\"xt\">soap:Body</span>", html, StringComparison.Ordinal);

        // A text-only element stays on one line rather than becoming a pointless fold.
        Assert.Contains("<span class=\"xt\">Date</span><span class=\"xp\">&gt;</span>2026-08-01", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_folds_nodes_past_the_default_open_depth()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.DeepJson);

        // Shallow levels open, deeper ones arrive folded so a deep payload shows its shape first.
        Assert.Contains("<details class=\"nd\" open>", html, StringComparison.Ordinal);
        Assert.Contains("<details class=\"nd\">", html, StringComparison.Ordinal);

        // Empty containers are values, not structures — no fold for them.
        Assert.Contains("<span class=\"jk\">&quot;empty&quot;</span><span class=\"jp\">:</span> <span class=\"jp\">{}</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"jk\">&quot;none&quot;</span><span class=\"jp\">:</span> <span class=\"jp\">[]</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_beautifies_a_truncated_json_body_and_says_so()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.Truncated);

        // The capture stops mid-payload, which is the ordinary case, not an exotic one. The missing
        // brackets are supplied so it can still be read as a tree...
        Assert.Contains("<details class=\"nd\" open>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"js\">&quot;Espinas&quot;</span>", html, StringComparison.Ordinal);

        // ...and the page says how many were added, so nobody reads them as remote service data.
        Assert.Contains("class=\"nl tr\"", html, StringComparison.Ordinal);
        // The fixture leaves 5 containers open: the root object, hotels[], its element, rooms[], its element.
        Assert.Contains("5 closing brackets added for display, not sent by the remote service", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_detects_payload_shape_from_the_payload_not_the_logged_content_type()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.PlainContentTypeBodies);

        // Both bodies are logged as text/plain. The JSON one still becomes a beautified tree...
        Assert.Contains("<span class=\"jk\">&quot;bookingId&quot;</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"cl\"><span class=\"mu\">…2</span>", html, StringComparison.Ordinal);

        // ...and so does the HTML one, doctype and void <hr> included.
        Assert.Contains("<span class=\"xp\">&lt;!DOCTYPE html&gt;</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"xt\">html</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"xt\">hr</span>", html, StringComparison.Ordinal);

        Assert.True(Count(html, "<details class=\"nd\"") >= 4,
            $"expected trees for both bodies, found {Count(html, "<details class=\"nd\"")} nodes");
    }

    [Fact]
    public void Render_looks_past_a_byte_order_mark_when_sniffing_a_body()
    {
        // U+FEFF is not whitespace to char.IsWhiteSpace, so an un-stripped BOM would both defeat the
        // sniff and then trip the tree emitter.
        var log = SampleLogs.PlainContentTypeBodies.Replace("{\"event\"", "﻿{\"event\"", StringComparison.Ordinal);
        var html = LogHtmlRenderer.Render(log);

        Assert.Contains("<span class=\"jk\">&quot;bookingId&quot;</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_gives_payload_panels_a_background_a_step_darker_than_the_page()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // Derived from --bg, so every theme gets a darker panel with no per-palette entry. The oklch
        // form must come last: it subtracts a fixed perceptual lightness, which is what makes the step
        // visible on a near-black page as well as a white one.
        Assert.Contains("background:oklch(from var(--bg) calc(l - 0.045) c h)", html, StringComparison.Ordinal);

        var panel = html[html.IndexOf(".bd{", StringComparison.Ordinal)..];
        panel = panel[..panel.IndexOf('}')];
        Assert.EndsWith("background:oklch(from var(--bg) calc(l - 0.045) c h);\nborder:1px solid var(--brd);border-radius:5px;padding:8px 10px;margin:2px 0 6px",
            panel.Replace("\r\n", "\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void Render_beautifies_an_html_error_page_body()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // The 504 body is HTML, not XML: <hr> never closes. Treating it as awaiting </hr> mismatched at
        // </body> and cost the whole page its tree — and a proxy error page is one of the commonest
        // non-JSON bodies in these captures.
        Assert.Contains("<summary><span class=\"tw\"></span><span class=\"xp\">&lt;</span><span class=\"xt\">html</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"xt\">hr</span>", html, StringComparison.Ordinal);

        // Still escaped, still not live markup.
        Assert.DoesNotContain("<title>504 Gateway Time-out</title>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_beautifies_a_body_carrying_an_element_named_source()
    {
        // Some XML replies carry an unprefixed <source> in every PNR reply's carbon-dioxide free text. Read as
        // HTML's void <source>, the open tag was consumed, the close mismatched, and the WHOLE body
        // dropped to the flat colorizer — a 13 KB PNR_Reply rendered as one unbroken line.
        var log = SampleLogs.SoapTransaction.Replace(
            "<Result count=\"0\"><Message>موردی یافت نشد</Message></Result>",
            "<Result count=\"0\"><freeTextDetails><source>S</source><encoding>7</encoding></freeTextDetails></Result>",
            StringComparison.Ordinal);

        var html = LogHtmlRenderer.Render(log);

        Assert.Contains("<span class=\"xt\">freeTextDetails</span>", html, StringComparison.Ordinal);

        // The text-only one-line path: open tag, value, close tag — not a swallowed void element.
        Assert.Contains("<span class=\"xt\">source</span><span class=\"xp\">&gt;</span>S<span class=\"xp\">&lt;/</span><span class=\"xt\">source</span>",
            html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_puts_the_node_toggle_at_the_nodes_own_indentation()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // Indent text first, then the toggle — so a nested node's [+] sits under its parent's tokens
        // rather than in a gutter at the far left. A ::before could not be placed after the indent.
        Assert.Contains("<summary>  <span class=\"tw\"></span>", html, StringComparison.Ordinal);
        Assert.Contains("<summary><span class=\"tw\"></span>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("details.nd>summary::before", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_drops_the_terminator_glyph()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // Still present in ?raw=1; it just adds nothing to the rendered page.
        Assert.DoesNotContain("🔚", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_drops_the_terminator_glyph_when_it_is_glued_to_the_next_action_banner()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactionsGluedTerminator);

        Assert.DoesNotContain("🔚", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_opens_a_transaction_on_a_banner_glued_to_the_previous_terminator()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactionsGluedTerminator);

        // The writers emit no separator between two calls, so the second transaction's banner arrives
        // as "🔚====… Action: [Confirm] ====". Both transactions still get their own banner.
        Assert.Equal(2, Count(html, "<span class=\"ab\">"));
    }

    [Fact]
    public void Render_closes_the_previous_block_at_a_glued_action_banner()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactionsGluedTerminator);

        // The regression this pins is not a missing banner but a missing block end: the same predicate
        // decides both, so a banner the walk cannot see also fails to terminate the Response above it,
        // and the whole second transaction renders swallowed inside the first one's block.
        var secondBanner = html.LastIndexOf("<span class=\"ab\">", StringComparison.Ordinal);
        var opened = Count(html[..secondBanner], "<details class=\"bk");
        var closed = Count(html[..secondBanner], "</details>");

        Assert.Equal(2, opened);
        // Every block opened before the second banner is closed before it — payload panels included.
        Assert.True(closed >= opened, $"{opened} blocks open at the second banner, only {closed} closes before it.");
        Assert.DoesNotContain("<div class=\"l\">🔚", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_shows_how_long_each_transaction_took_after_its_ordinal()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // "Reply Time:" less "Request Time:", per transaction: 12:37:00.452 → 12:38:00.464 is just over
        // a minute, 12:38:05.100 → 12:38:07.921 just under three seconds. Asserted as the whole row, so
        // this pins the order — ordinal, action, duration — along with the label and the value. The
        // label earns its width: "2.82s" beside an action name reads as a timeout as easily as elapsed.
        Assert.Contains("<span class=\"an\">#1</span><span class=\"ab\">Action: [Confirm]</span><span class=\"ad\">Duration: 60.01s</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"an\">#2</span><span class=\"ab\">Action: [Confirm]</span><span class=\"ad\">Duration: 2.82s</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_repeats_the_duration_inside_the_response_block()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // Its own section between "Reply Time:" and "Headers:" — beside the stamp the interval is
        // measured TO, and ahead of where the response proper starts. Shaped like the sections around
        // it (label, rule, value) so it is found by someone scanning labels down the block.
        Assert.Contains(
            "<div class=\"l tm\">2026-07-27<span class=\"ts\"> ⣿ </span>12:38:00.464</div>"
            + "<div class=\"l\"></div><div class=\"l lb\">Duration:</div><hr class=\"rl\">"
            + "<div class=\"l tm\">60.01s</div>",
            html, StringComparison.Ordinal);

        // Once per transaction, in the Response only: the Request block carries just one of the two
        // stamps, so there is nothing there to measure against.
        Assert.Equal(2, Count(html, "<div class=\"l lb\">Duration:</div>"));

        var firstRequest = html.IndexOf("<span class=\"bl\">Request</span>", StringComparison.Ordinal);
        var firstResponse = html.IndexOf("<span class=\"bl\">Response</span>", StringComparison.Ordinal);
        Assert.DoesNotContain("Duration:</div>", html[firstRequest..firstResponse], StringComparison.Ordinal);
    }

    [Fact]
    public void Render_says_nothing_about_duration_when_the_capture_has_no_reply()
    {
        // Half a transaction is the ordinary case here, not an exotic one — a request logged and the
        // reply never written, or a file cut mid-payload. A pill with no number beats an invented one.
        var html = LogHtmlRenderer.Render(SampleLogs.Truncated);

        Assert.Contains("class=\"an\">#1</span>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"ad\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_collapses_the_double_blank_the_writer_puts_under_an_action_banner()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // RestApiRequestExtensions closes the banner with br2 and then br — two blank lines, of which
        // one is the separator. Both used to render, so every expanded transaction opened on a double
        // gap. Exactly one empty line now stands between the pill and the Request block.
        const string opener = "<div class=\"aa\">";

        foreach (var at in Occurrences(html, opener))
            Assert.StartsWith("<div class=\"l\"></div><details class=\"bk", html[(at + opener.Length)..], StringComparison.Ordinal);
    }

    [Fact]
    public void Render_treats_the_glued_and_split_terminator_forms_alike()
    {
        // The newline between "🔚" and the banner is the only difference, and it is decoration the walk
        // drops either way — so the two must produce the same document. Everything but the embedded raw
        // log, which is faithfully the bytes it was handed and so legitimately differs.
        var split = StripRaw(LogHtmlRenderer.Render(SampleLogs.TwoTransactions));
        var glued = StripRaw(LogHtmlRenderer.Render(SampleLogs.TwoTransactionsGluedTerminator));

        Assert.Equal(split, glued);
    }

    [Fact]
    public void Render_does_not_underline_the_parsed_header_twice()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // The parsed header block already carries a bottom border, so the writer's 70-'=' rule that
        // follows it is dropped. Nothing between the header and the first action banner draws a rule.
        var beforeFirstAction = html[..html.IndexOf("class=\"ab\"", StringComparison.Ordinal)];
        Assert.DoesNotContain("<hr class=\"rl\">", beforeFirstAction, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_places_the_payload_actions_inside_the_panel_but_outside_the_copied_text()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // Every action group sits immediately inside .bd and ahead of .bc — visible over the payload on
        // hover, and structurally incapable of landing inside the element whose text gets copied.
        Assert.Equal(Count(html, "class=\"acts\""), Count(html, "<div class=\"bd\"><span class=\"acts\">"));
        Assert.Equal(4, Count(html, "class=\"acts\""));
    }

    [Fact]
    public void Render_falls_back_to_flat_colorizing_when_xml_is_malformed()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.MalformedXml);

        Assert.DoesNotContain("class=\"nd\"", html, StringComparison.Ordinal);
        Assert.Contains("Bed &amp; Breakfast", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_titles_the_page_from_the_file_header()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // The remote service and the id, not the header's own wording — the page shows all three fields at
        // the top — then the call, which is what tells two tabs on the same remote service apart.
        Assert.Contains("<title>Log ⣿ Northwind [398] ⣿ Action: Confirm</title>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_titles_a_capture_with_no_action_banner_without_a_dangling_separator()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.DeepJson);

        Assert.Contains("<title>Log ⣿ Northwind [398]</title>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Action:</title>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_titles_the_action_as_the_remote_side_wrote_it()
    {
        // The download stem has to be filename-safe and the title does not, so the two forms diverge:
        // "Get Fare Rules" reads as three words in a tab and as "Get-Fare-Rules" in a saved file.
        var log = SampleLogs.TwoTransactions.Replace("Action: [Confirm]", "Action: [Get Fare Rules]", StringComparison.Ordinal);
        var html = LogHtmlRenderer.Render(log);

        Assert.Contains("<title>Log ⣿ Northwind [398] ⣿ Action: Get Fare Rules</title>", html, StringComparison.Ordinal);
        Assert.Contains("data-file=\"Northwind-398-Get-Fare-Rules\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_falls_back_to_the_whole_header_line_when_its_fields_do_not_parse()
    {
        var html = LogHtmlRenderer.Render("######## note #### another note\n" + new string('=', 70));

        // No "Key: Value" pairs to compact, so the line itself becomes the title — with the writer's
        // "####" run swapped for the separator the rest of the page uses.
        Assert.Contains("<title>Log ⣿ note ⣿ another note</title>", html, StringComparison.Ordinal);
    }

    /// <summary>Wraps a payload in the smallest capture the renderer will accept.</summary>
    private static string BodyOnly(string body) =>
        "######## Service: [x] #### Id: [1] #### ServiceBase: x [1]\r\n" + new string('=', 70)
        + "\r\n\r\n##################### Response #####################\r\n\r\nBody:\r\n"
        + new string('=', 16) + "\r\n⸨\r\n" + body + "\r\n⸩\r\n";

    private static int TreeNodes(string body) =>
        Count(LogHtmlRenderer.Render(BodyOnly(body)), "<details class=\"nd");

    [Theory]
    [InlineData("area")]
    [InlineData("base")]
    [InlineData("br")]
    [InlineData("col")]
    [InlineData("embed")]
    [InlineData("hr")]
    [InlineData("img")]
    [InlineData("input")]
    [InlineData("link")]
    [InlineData("meta")]
    [InlineData("param")]
    [InlineData("source")]
    [InlineData("track")]
    [InlineData("wbr")]
    public void Render_trees_an_xml_container_that_shares_an_html_void_name(string name)
    {
        // These are ordinary English words and XML vocabularies use them as containers — one NDC API
        // sends <Link>…</Link> in every shopping response, another <source>S</source> in every PNR. The
        // emitter is strict, so treating one as void mismatched at its close and dropped the WHOLE body
        // to the flat colorizer: a 132 KB response lost its tree over a 123-character subtree.
        var pascal = char.ToUpper(name[0]) + name[1..];

        Assert.True(TreeNodes($"<root><{name}>v</{name}></root>") > 0, $"<{name}> as a container");
        Assert.True(TreeNodes($"<root><{pascal}>v</{pascal}></root>") > 0, $"<{pascal}> as a container");
    }

    [Fact]
    public void Render_still_trees_html_where_those_names_really_are_void()
    {
        // The reason the list exists: an error page from something in front of the API. A bare <hr>
        // never closes, and before the list was added this mismatched at </body> and lost its tree.
        Assert.True(TreeNodes(
            "<html><head><title>504</title></head><body><center><h1>504</h1></center>"
            + "<hr><center>nginx/1.2</center></body></html>") > 0);

        Assert.True(TreeNodes("<div><p>a<br>b</p><img src=\"x\"><hr></div>") > 0);
        Assert.True(TreeNodes("<div><p>a<br/>b</p></div>") > 0);

        // The close-tag scan matches on a whole name: </Linkage> must not answer for <Link>.
        Assert.True(TreeNodes("<root><Linkage>v</Linkage></root>") > 0);
    }

    [Fact]
    public void Render_carries_the_named_service_base_the_writer_now_emits()
    {
        // CustomMessageInspector writes "ServiceBase: Northwind [400023]" — the name resolved on the side
        // that has the enum, so the viewer has nothing to look up. The value reaches the page verbatim,
        // inner brackets and all, which is the whole reason the writer leaves it unbracketed: the reader
        // unwraps an outer pair at the FIRST "]", and would otherwise truncate it to "Northwind [400023".
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions.Replace(
            "#### BaseId: 400023", "#### ServiceBase: Northwind [400023]", StringComparison.Ordinal));

        Assert.Contains("<span class=\"fk\">ServiceBase:</span><span class=\"fv\">Northwind [400023]</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_breaks_the_file_header_into_one_labelled_line_per_field()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        Assert.Contains("<span class=\"fk\">Service:</span><span class=\"fv\">Northwind [398]</span>", html, StringComparison.Ordinal);
        // The fixture is a capture in the older form, so its third field is still "BaseId" and still a
        // bare number — carried through exactly as written, like every field here.
        Assert.Contains("<span class=\"fk\">BaseId:</span><span class=\"fv\">400023</span>", html, StringComparison.Ordinal);

        // Two rows, not three: Id folds into Service so the two identifiers read the same way. And
        // the raw one-line form is gone.
        Assert.Equal(2, Count(html, "class=\"l fi\""));
        Assert.DoesNotContain("<span class=\"fk\">Id:</span>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"l fh raw\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_drops_the_legacy_stray_parenthesis_from_the_parsed_id()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.SoapTransaction);

        // The value is unwrapped from its brackets, which takes the stray ")" with it — and the id is
        // read out of the folded Service row now, which is the only place it appears.
        Assert.Contains("<span class=\"fk\">Service:</span><span class=\"fv\">Fabrikam [427]</span>", html, StringComparison.Ordinal);
        Assert.DoesNotContain(">427)<", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_falls_back_to_the_raw_header_when_the_shape_is_unfamiliar()
    {
        var html = LogHtmlRenderer.Render("######## some future header nobody parsed yet\n" + new string('=', 70));

        // Shown verbatim rather than swallowed — the same degrade-don't-drop rule as the line walk.
        Assert.Contains("class=\"l fh raw\"", html, StringComparison.Ordinal);
        Assert.Contains("some future header nobody parsed yet", html, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"l fi\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_still_handles_the_legacy_file_header_with_its_stray_parenthesis()
    {
        // CustomMessageInspector.FileHeader emitted "Id: [427])" for years, so every capture already on
        // disk has it. Dropping it from the writer must not change how those files read.
        var html = LogHtmlRenderer.Render(SampleLogs.SoapTransaction);

        // Title and download stem are both built from the parsed values, so the stray ")" reaches
        // neither — it survives only in the header block, which shows the line as it was written.
        Assert.Contains("<title>Log ⣿ Fabrikam [427] ⣿ Action: Search</title>", html, StringComparison.Ordinal);
        Assert.Contains("data-file=\"Fabrikam-427-Search\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_honours_an_explicit_title()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions, "Booking 1361444");

        // Between the marker and the action, like a derived one would be: the marker identifies the
        // page and the action describes the capture, neither of which the caller's name replaces.
        Assert.Contains("<title>Log ⣿ Booking 1361444 ⣿ Action: Confirm</title>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_titles_a_nameless_capture_without_a_dangling_marker()
    {
        var html = LogHtmlRenderer.Render("");

        // Nothing to put behind the separator, so the separator goes too — not "Log ⣿ ".
        Assert.Contains("<title>Log</title>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_names_the_raw_download_after_the_base_alone_when_no_action_opens_the_capture()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.DeepJson);

        Assert.Contains("data-file=\"Northwind-398\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_embeds_a_favicon_so_a_saved_copy_keeps_its_icon()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        // A data: URI, not a path — the page is opened from disk as often as it is served, and a
        // /favicon.ico reference would 404 in both cases.
        const string prefix = "data:image/svg+xml;base64,";
        Assert.Contains("<link rel=\"icon\" href=\"" + prefix, html, StringComparison.Ordinal);

        // The first href on the page is the icon's; the font <option>s carry data-href instead.
        var svg = Encoding.UTF8.GetString(Convert.FromBase64String(Attribute(html, "href")[prefix.Length..]));

        // Rectangles on a 16×16 grid, not a <text> element: at the 16px a favicon is rasterized at,
        // one cell is one device pixel and nothing is antialiased. A font glyph cannot be.
        Assert.Contains("shape-rendering=\"crispEdges\"", svg, StringComparison.Ordinal);
        Assert.DoesNotContain("<text", svg, StringComparison.Ordinal);
        Assert.Contains("fill=\"#000\"", svg, StringComparison.Ordinal);
        Assert.Contains("fill=\"#fff\"", svg, StringComparison.Ordinal);

        // Antialiasing is drawn, not computed: a grey layer under the white one covers the cells a
        // round stroke would only partly fill, so the bowls read as curves without the rasterizer
        // being allowed to soften the stems too.
        Assert.Contains("fill=\"#6e6e6e\"", svg, StringComparison.Ordinal);
        Assert.True(svg.IndexOf("fill=\"#6e6e6e\"", StringComparison.Ordinal)
                  < svg.IndexOf("fill=\"#fff\"", StringComparison.Ordinal),
            "the grey layer must be painted under the white one");

        // Every cell edge lands on a multiple of 4 — that is what "on the grid" means here, and a
        // stray odd coordinate would blur the whole icon at 16px.
        foreach (Match m in Regex.Matches(svg, @"(?:x|y|width|height)=""(\d+)"""))
            Assert.True(int.Parse(m.Groups[1].Value) % 4 == 0, $"{m.Value} is off the 4-unit grid");
    }

    /// <summary>The value of the first occurrence of a double-quoted attribute.</summary>
    private static string Attribute(string html, string name)
    {
        var at = html.IndexOf(name + "=\"", StringComparison.Ordinal);
        Assert.True(at >= 0, $"attribute {name} not found");

        var start = at + name.Length + 2;
        var end = html.IndexOf('"', start);
        Assert.True(end > start, $"attribute {name} not terminated");

        return html[start..end];
    }

    /// <summary>
    /// The embedded capture, inflated — gzip under base64, the pair the page's
    /// <c>DecompressionStream('gzip')</c> expects.
    /// </summary>
    private static string DecodeRaw(string html)
    {
        var compressed = Convert.FromBase64String(Attribute(html, "data-rawz"));

        using var gzip = new GZipStream(new MemoryStream(compressed), CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);

        return reader.ReadToEnd();
    }

    [Fact]
    public void Render_closes_the_request_block_at_a_legacy_reply()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.ExceptionReplyAfterRequest);

        var rq = html.IndexOf("<details class=\"bk rq", StringComparison.Ordinal);
        var rs = html.IndexOf("<details class=\"bk rs", StringComparison.Ordinal);

        Assert.True(rq >= 0, "the request block is still rendered");
        Assert.True(rs > rq, "the legacy reply opens a response block after it");

        // The defect this pins: the exception has no Response banner and no terminator ahead of it, so
        // the request block used to run to the end of the file and swallow it. Everything between the
        // two block openings is the request — the failure must not appear in it.
        Assert.DoesNotContain("RestApiTimeoutException", html[rq..rs], StringComparison.Ordinal);
        Assert.Contains("RestApiTimeoutException", html[rs..], StringComparison.Ordinal);
    }

    [Fact]
    public void Render_emits_exactly_one_block_per_half_of_a_failed_call()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.ExceptionReplyAfterRequest);

        Assert.Equal(1, Count(html, "<details class=\"bk rq"));
        Assert.Equal(1, Count(html, "<details class=\"bk rs"));

        // The request block takes no status colour — only a response has a status to be coloured by.
        Assert.Contains("<details class=\"bk rq\" open>", html, StringComparison.Ordinal);

        Assert.Equal(Count(html, "<details class="), Count(html, "</details>"));
    }

    [Fact]
    public void Render_lifts_the_legacy_reply_stamp_into_a_real_reply_time_section()
    {
        var html = StripRaw(LogHtmlRenderer.Render(SampleLogs.ExceptionReplyAfterRequest));

        var rs = html.IndexOf("<details class=\"bk rs", StringComparison.Ordinal);
        var block = html[rs..];

        // The stamp rides inline on the marker, so it is lifted into the grammar's own label + rule +
        // value — the same transformation the file header gets — and gets the timestamp treatment every
        // other stamp on the page has, U+28FF between date and time included.
        Assert.Contains("<div class=\"l lb\">Reply Time:</div><hr class=\"rl\">", block, StringComparison.Ordinal);
        Assert.Contains("<div class=\"l tm\">2026-08-11<span class=\"ts\"> ⣿ </span>14:54:45.262</div>", block, StringComparison.Ordinal);

        // Both marker lines are decoration the render replaces — the stamp line became the label above,
        // the payload marker becomes the Body: panel below — so neither survives as a raw line, the same
        // treatment the 🔚 terminator gets.
        Assert.DoesNotContain("#### Replay Time:", html, StringComparison.Ordinal);
        Assert.DoesNotContain("#### Replay:", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_puts_a_logged_exception_in_a_foldable_exception_panel()
    {
        var html = StripRaw(LogHtmlRenderer.Render(SampleLogs.ExceptionReplyAfterRequest));

        var rs = html.IndexOf("<details class=\"bk rs", StringComparison.Ordinal);
        var block = html[rs..];

        // The payload has no ⟦ ⟧ pair, so the marker bounds it. It gets the panel a delimited body gets —
        // labelled for what it holds, which is not a payload the remote service sent.
        Assert.Contains("<details class=\"pn\" open><summary><span class=\"lb\">Exception:</span></summary>", block, StringComparison.Ordinal);
        Assert.DoesNotContain("<span class=\"lb\">Body:</span>", block, StringComparison.Ordinal);

        // "Exception :: " is the writer's own annotation and the label now carries that word, so the prefix
        // comes off — what you copy out of the panel is the exception itself, starting at its type. Anchored
        // on the start of .bc rather than on the substring: the remote service's own message contains
        // "…TimeoutException :: request Timeout", which is not the prefix and must survive.
        Assert.DoesNotContain("<div class=\"bc\">Exception ::", html, StringComparison.Ordinal);
        Assert.Contains("<div class=\"bc\"><span class=\"eq\">RestApiCommunication.Exceptions.</span>", block, StringComparison.Ordinal);
        Assert.Contains("RestApiTimeoutException :: request Timeout", block, StringComparison.Ordinal);

        // The whole trace, not just its first line. Asserted on the members alone, because the colorizer
        // splits a frame's qualifier from its member and "RestApiClient.Execute" is no longer contiguous.
        Assert.Contains("SendWithTimeoutAndCancellationAsync", block, StringComparison.Ordinal);
        Assert.Contains("<span class=\"em\">Execute</span>", block, StringComparison.Ordinal);
        Assert.Equal(3, Count(block, "<span class=\"ek\">at</span> "));

        // A caption inside .bc would land in the clipboard — the structural rule the suite already pins.
        Assert.Equal(Count(html, "<details class="), Count(html, "</details>"));
    }

    [Fact]
    public void Render_marks_a_failed_call_like_a_server_error()
    {
        var html = StripRaw(LogHtmlRenderer.Render(SampleLogs.ExceptionReplyAfterRequest));

        // No status line exists — the call never got one — but the block is a failure and should read as
        // one, so it takes the same border a 5xx takes.
        Assert.Contains("<details class=\"bk rs s5\" open>", html, StringComparison.Ordinal);

        // Its own marker, not the 5xx ⛔: one is a status the remote service sent, the other is a call that never
        // completed, and both take the same colour. Tripled so it outshouts every single-glyph marker on
        // the page, which is warranted on the one block that means the call did not happen.
        Assert.Contains("<summary>Response <span class=\"se\">❌ ❌ ❌</span></summary>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("⛔", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_colourizes_the_stack_trace_frames()
    {
        var html = StripRaw(LogHtmlRenderer.Render(SampleLogs.ExceptionReplyAfterRequest));

        // The exception's own type: namespace muted, type name in the error colour.
        Assert.Contains("<span class=\"eq\">RestApiCommunication.Exceptions.</span><span class=\"ex\">RestApiTimeoutException</span>", html, StringComparison.Ordinal);

        // A frame: the "at" keyword, the qualifier muted, the member in the method colour.
        Assert.Contains("<span class=\"ek\">at</span> ", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"em\">SendWithTimeoutAndCancellationAsync</span>", html, StringComparison.Ordinal);

        // An argument: type coloured, parameter name left plain.
        Assert.Contains("<span class=\"ep\">HttpClient</span> client", html, StringComparison.Ordinal);

        // A generic member keeps its suffix rather than being split on the '.' inside a type argument.
        Assert.Contains("<span class=\"em\">RunSync[T]</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_drops_a_legacy_reply_marker_that_has_no_payload_under_it()
    {
        const string noBody = """
######## Service: [Fabrikam] #### Id: [427]) #### BaseId: 400091
======================================================================

============================================================================================ Action: [Void] ======================

##################### Request #####################

Request Time:
================
2026-08-11 10:00:00.000

Url:
================
[POST]  https://fabrikam.example/void.asmx

#### Replay Time: 2026-08-11 10:00:01.500

#### Replay:

""";

        var html = StripRaw(LogHtmlRenderer.Render(noBody));

        // Nothing came back. The marker is decoration either way, so it is dropped rather than left as a
        // lone unstyled line — and no empty Body: panel is invented to hold a payload that does not exist.
        Assert.DoesNotContain("#### Replay:", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<span class=\"lb\">Body:</span>", html, StringComparison.Ordinal);

        // The reply itself is still a block, still stamped, and still measured.
        Assert.Equal(1, Count(html, "<details class=\"bk rs"));
        Assert.Contains("<div class=\"l lb\">Reply Time:</div>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"ad\">Duration: 1.5s</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_measures_a_transaction_whose_reply_stamp_is_only_on_the_legacy_marker()
    {
        var html = StripRaw(LogHtmlRenderer.Render(SampleLogs.ExceptionReplyAfterRequest));

        // 14:54:45.262 less 14:54:35.253. The stamp sits inline on "#### Replay Time:", where the
        // label-rule-value lookup cannot see it, so before the fallback a timed-out call — the one case
        // where the elapsed time IS the finding — showed no duration at all.
        Assert.Contains("<span class=\"ad\">Duration: 10.01s</span>", html, StringComparison.Ordinal);

        // And again inside the block, beside the stamp it is measured TO — the row a modern Response
        // block carries between "Reply Time:" and "Headers:".
        var rs = html.IndexOf("<details class=\"bk rs", StringComparison.Ordinal);

        Assert.Contains(
            "<div class=\"l lb\">Duration:</div><hr class=\"rl\"><div class=\"l tm\">10.01s</div>",
            html[rs..],
            StringComparison.Ordinal);

        // Once, not twice: spent when the lifted stamp is emitted, so the walk below cannot re-emit it.
        Assert.Equal(1, Count(html, "<div class=\"l lb\">Duration:</div>"));
    }

    [Fact]
    public void Render_accepts_the_other_legacy_reply_spacing()
    {
        var html = StripRaw(LogHtmlRenderer.Render(SampleLogs.LegacySoapReplySpacing));

        // "#### Replay Time : " / "#### Replay : " — a space before each colon, which is what the two
        // SOAP inspectors write. Matched by words, so it opens the same block the other spelling does,
        // and its stamp is lifted the same way.
        Assert.Equal(1, Count(html, "<details class=\"bk rs"));
        Assert.Contains("<div class=\"l lb\">Reply Time:</div>", html, StringComparison.Ordinal);
        Assert.Contains("09:15:04.400", html, StringComparison.Ordinal);

        // And its payload panels the same way — this one is XML, so it goes through the tree emitter.
        Assert.Contains("<span class=\"lb\">Body:</span>", html, StringComparison.Ordinal);
        Assert.Contains("TicketResult", html, StringComparison.Ordinal);
        Assert.DoesNotContain("#### Replay :", html, StringComparison.Ordinal);

        // The legacy REQUEST half is not a block — it has no banner — so it stays loose lines above the
        // reply, exactly as it rendered before. Only the reply half is claimed here.
        Assert.Equal(0, Count(html, "<details class=\"bk rq"));
        Assert.Contains("####Request :", html, StringComparison.Ordinal);

        // And no duration: the pair needs "Request Time:", which the legacy request half does not write
        // — it writes "#### Send Time :". The reply stamp alone measures nothing.
        Assert.DoesNotContain("class=\"ad\">Duration:", html, StringComparison.Ordinal);
    }

    /// <summary>Drops the <c>data-rawz</c> payload, which mirrors the input rather than the render.</summary>
    private static string StripRaw(string html)
    {
        const string marker = " data-rawz=\"";

        var at = html.IndexOf(marker, StringComparison.Ordinal);
        if (at < 0)
            return html;

        var end = html.IndexOf('"', at + marker.Length);
        return end < 0 ? html : html.Remove(at, end - at + 1);
    }

    private static IEnumerable<int> Occurrences(string haystack, string needle)
    {
        var at = 0;

        while ((at = haystack.IndexOf(needle, at, StringComparison.Ordinal)) >= 0)
        {
            yield return at;
            at += needle.Length;
        }
    }

    private static int Count(string haystack, string needle)
    {
        var count = 0;
        var at = 0;

        while ((at = haystack.IndexOf(needle, at, StringComparison.Ordinal)) >= 0)
        {
            count++;
            at += needle.Length;
        }

        return count;
    }
}
