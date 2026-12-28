using RestApiCommunication.Internal;
using System;
using RestApiCommunication.LogViewer;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// The cURL repro is no longer written into a capture — the renderer rebuilds it from the capture's
/// own Url:/Headers:/Body: sections plus the Transmit: facts line. Captures written before that change
/// still carry a real ❮…❯ block and must keep rendering it, so both paths live here permanently:
/// archived logs are never rewritten.
/// </summary>
public class SynthesizedCurlTests
{
    private static int CountOccurrences(string haystack, string needle)
    {
        var count = 0;
        for (var i = haystack.IndexOf(needle, StringComparison.Ordinal); i >= 0;
             i = haystack.IndexOf(needle, i + needle.Length, StringComparison.Ordinal))
            count++;

        return count;
    }

    /// <summary>
    /// A new-format capture (no embedded cURL block) whose <c>Headers:</c> section uses the COLON
    /// shape — what <c>PublicApiLoggingMiddleware.FormatHeaders</c> writes — rather than the remote service
    /// log's column alignment. <c>X-Note</c> carries two spaces inside its VALUE, which is the shape
    /// that used to mis-split.
    /// </summary>
    private const string ColonFormHeaders = """
##################### Request #####################

Url:
================
[POST] https://api.example.com/v1/book

Headers:
================
Content-Type: application/json
X-Note: a  b
X-API-Key: ***

Body:
================
⸨
{"bookingId":"1"}
⸩

""";

    [Fact]
    public void Colon_form_headers_are_read_back_into_the_synthesized_command()
    {
        // The public-API writer's own Headers: shape had no fixture anywhere in the suite — every
        // other capture here is column-aligned — so the branch that parses it could be deleted and
        // nothing would fail. It is the shape this renderer is explicitly built to also read.
        // The colorizer wraps each argument, so assertions match the rendered form.
        var panel = CurlPanel(LogHtmlRenderer.Render(ColonFormHeaders));

        Assert.Contains("<span class=\"cs\">&quot;Content-Type: application/json&quot;</span>", panel, StringComparison.Ordinal);
        Assert.Contains("<span class=\"cs\">&quot;X-API-Key: ***&quot;</span>", panel, StringComparison.Ordinal);
        // The regression: trying the two-space gap first split this into name "X-Note: a" / value "b".
        Assert.Contains("<span class=\"cs\">&quot;X-Note: a  b&quot;</span>", panel, StringComparison.Ordinal);
    }

    [Fact]
    public void A_curl_line_inside_a_payload_does_not_suppress_the_synthesized_panel()
    {
        // HasCurlSection decides ONCE for the whole file, so a false positive removes the panel from
        // every block in the capture. It asks FindSectionStart(requireRule: true) rather than matching
        // the text, which is what stops a payload line reading "cURL:" from counting as a section.
        var log = ColonFormHeaders.Replace("{\"bookingId\":\"1\"}", "{\"note\":\"see\"}\ncURL:\n{\"x\":1}");

        Assert.Equal(1, CountOccurrences(LogHtmlRenderer.Render(log), "<span class=\"lb\">cURL:</span>"));
    }

    [Fact]
    public void A_new_format_capture_gets_a_synthesized_curl_panel()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.NewFormatWithTransmit);

        // The colorizer wraps the command and each flag, so assertions match the rendered form:
        // "curl" in .cc, every "-…" flag in .cf, with its argument left plain beside it.
        Assert.Contains("<span class=\"lb\">cURL:</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"cc\">curl</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"cf\">-X</span> POST", html, StringComparison.Ordinal);
        Assert.Contains("connect.northwind.net/v1/booking/1361444", html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_transmit_facts_reach_the_synthesized_command()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.NewFormatWithTransmit);

        Assert.Contains("<span class=\"cf\">--max-time</span> 300", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"cf\">--tlsv1.2</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Headers_are_taken_from_the_capture_already_masked()
    {
        // The write path masked X-API-Key. The renderer must carry that through, never re-derive it.
        var html = LogHtmlRenderer.Render(SampleLogs.NewFormatWithTransmit);

        Assert.Contains("X-API-Key: ***", html, StringComparison.Ordinal);
    }

    /// <summary>
    /// Just the cURL panel. Every assertion about the SYNTHESIZED command has to be scoped this way:
    /// the Body: and Headers: panels render the same text higher up the page, so a bare Contains
    /// against the whole document passes even when AppendSynthesizedCurl emits nothing.
    /// </summary>
    /// <remarks>
    /// Bounded at BOTH ends. Slicing to end-of-document bounded the content only from above, so the
    /// guarantee held for a single-transaction fixture and quietly evaporated on a multi-transaction
    /// one — where everything after the first panel, including the next transaction's Headers: and
    /// Body:, was still in scope. It also swallowed the trailing script block. The panel's own
    /// closing tag is the honest boundary.
    /// </remarks>
    private static string CurlPanel(string html)
    {
        const string marker = "<span class=\"lb\">cURL:</span>";
        const string panelEnd = "</div></div></details>";

        var at = html.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(at >= 0, "no cURL panel was rendered");

        var end = html.IndexOf(panelEnd, at, StringComparison.Ordinal);
        Assert.True(end >= 0, "the cURL panel was never closed");

        return html[at..(end + panelEnd.Length)];
    }

    [Fact]
    public void The_body_is_taken_from_the_capture()
    {
        var panel = CurlPanel(LogHtmlRenderer.Render(SampleLogs.NewFormatWithTransmit));
        Assert.Contains("bookingId", panel, StringComparison.Ordinal);
    }

    [Fact]
    public void A_capture_with_no_transmit_line_synthesizes_without_flags()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.NewFormatNoTransmit);

        Assert.Contains("<span class=\"lb\">cURL:</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"cf\">-X</span> GET", html, StringComparison.Ordinal);
        Assert.DoesNotContain("--max-time", html, StringComparison.Ordinal);
        Assert.DoesNotContain("--tlsv1", html, StringComparison.Ordinal);
        Assert.DoesNotContain("--proxy", html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_old_format_capture_still_renders_its_embedded_block()
    {
        var html = LogHtmlRenderer.Render(SampleLogs.TwoTransactions);

        Assert.Contains("<span class=\"lb\">cURL:</span>", html, StringComparison.Ordinal);
        Assert.Contains("connect.northwind.net/v1/booking/1361444", html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_old_format_capture_is_not_given_a_SECOND_curl_panel()
    {
        // The whole point of the HasCurlSection guard: an embedded block must suppress synthesis, or
        // every archived capture would render the command twice.
        const string oldFormat = """
##################### Request #####################

Url:
================
[GET]  https://api.example/api/ping

Headers:
================
Accept        application/json

cURL:
================
❮
curl -X GET -H "Accept: application/json" "https://api.example/api/ping"
❯

""";

        var html = LogHtmlRenderer.Render(oldFormat);
        Assert.Equal(1, CountOccurrences(html, "<span class=\"lb\">cURL:</span>"));
    }

    [Fact]
    public void A_response_block_gets_no_curl_panel()
    {
        // Only a request can be replayed. Synthesis is gated on isRequest.
        const string responseOnly = """
##################### Response #####################

Reply Time:
================
2026-08-08 11:02:44

Headers:
================
HTTPS/1.1 200 OK

Content-Type  application/json

Body:
================
⟦
{"ok":true}
⟧
🔚
""";

        var html = LogHtmlRenderer.Render(responseOnly);
        Assert.Equal(0, CountOccurrences(html, "<span class=\"lb\">cURL:</span>"));
    }

    [Fact]
    public void A_masked_body_stays_masked_in_the_synthesized_curl()
    {
        // Why masking at WRITE time is the right placement: the renderer can only ever see what the
        // file holds, so the cURL it builds inherits the mask instead of needing its own copy of the
        // rule. This is the end-to-end property the whole change rests on, so the fixture is built by
        // running the real masker over a real secret — asserting DoesNotContain against a marker that
        // was never in the fixture would hold no matter what the renderer did.
        const string secret = "S3CR3T-MARKER-VALUE";
        var maskedBody = SensitiveBodyMasker.Mask($"{{\"userName\":\"ali\",\"password\":\"{secret}\"}}");

        Assert.DoesNotContain(secret, maskedBody, StringComparison.Ordinal);   // the fixture is honest

        var log = $"""
##################### Request #####################

Url:
================
[POST]  https://api.example/login

Headers:
================
Content-Type  application/json

Body:
================
⸨
{maskedBody}
⸩

""";

        var panel = CurlPanel(LogHtmlRenderer.Render(log));

        Assert.DoesNotContain(secret, panel, StringComparison.Ordinal);
        // Scoped to the panel, and to the -d argument specifically, so it cannot pass off the Body: block.
        Assert.Contains("-d", panel, StringComparison.Ordinal);
        Assert.Contains("***", panel, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unmasked_secret_in_the_capture_WOULD_reach_the_panel()
    {
        // The control for the test above: proves the assertion there can fail. The renderer copies
        // whatever the file holds into the command — it is the write path, not the renderer, that keeps
        // secrets out — so a capture written without masking puts the secret straight into the repro.
        const string secret = "S3CR3T-MARKER-VALUE";

        var log = $$"""
##################### Request #####################

Url:
================
[POST]  https://api.example/login

Headers:
================
Content-Type  application/json

Body:
================
⸨
{"userName":"ali","password":"{{secret}}"}
⸩

""";

        Assert.Contains(secret, CurlPanel(LogHtmlRenderer.Render(log)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_proxified_url_loses_its_display_tilde_in_the_command()
    {
        const string log = """
##################### Request #####################

Url:
================
[GET]  ~ https://real.api.example/api/ping

Headers:
================
Accept        application/json

Transmit:
================
proxy=1

""";

        var html = LogHtmlRenderer.Render(log);

        Assert.Contains("https://real.api.example/api/ping", html, StringComparison.Ordinal);
        Assert.Contains("--proxy", html, StringComparison.Ordinal);
        // The tilde is a reader's marker, not part of the URL — it must not reach the command.
        Assert.DoesNotContain("\"~ https", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_request_block_with_no_url_section_is_skipped_rather_than_rendered_broken()
    {
        const string log = """
##################### Request #####################

MachineName:
================
WEB01

""";

        var html = LogHtmlRenderer.Render(log);
        Assert.Equal(0, CountOccurrences(html, "<span class=\"lb\">cURL:</span>"));
    }

    [Fact]
    public void A_truncated_body_is_marked_rather_than_silently_dropped_from_the_command()
    {
        // ReadDelimitedSection refuses half a body, because half a -d argument is worse than none.
        // Without a marker that left a SYNTACTICALLY COMPLETE command with no -d at all, which a
        // reader cannot tell from a genuine GET — and copying it replays the POST with an empty body.
        // A Url: that fails to parse already gets a visible <Unable to generate cURL: …>; this is the
        // same answer for the same class of problem.
        const string log = """
##################### Request #####################

Url:
================
[POST]  https://api.example/api/search

Body:
================
⸨
{"a":1}
""";

        var panel = CurlPanel(LogHtmlRenderer.Render(log));

        Assert.Contains("Body: omitted", panel, StringComparison.Ordinal);
        Assert.DoesNotContain("-d ", panel, StringComparison.Ordinal);
        // The rest of the command is still worth having — the marker replaces the body, not the repro.
        Assert.Contains("https://api.example/api/search", panel, StringComparison.Ordinal);
    }
}
