using System.Text.RegularExpressions;
using RestApiCommunication.LogViewer;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Captures are written with CRLF (<c>RestApiStringConstants.br</c>), but one that has been through a
/// text editor, a git checkout or a copy/paste can arrive with LF. The renderer splits lines itself
/// rather than relying on the platform, so the rendered log must not depend on which terminator the
/// capture carried — and no <c>'\r'</c> may survive into a rendered line.
/// </summary>
public class LineSplittingTests
{
    private static string Lf(string text) => text.Replace("\r\n", "\n");
    private static string Crlf(string text) => Lf(text).Replace("\n", "\r\n");

    // The three things on the page that legitimately carry their own line endings and are NOT the
    // rendered log: the "as raw" embed (a gzip+base64 copy of the capture, which round-trips the exact
    // bytes it was handed on purpose, terminators included), and the static stylesheet and script.
    private static readonly Regex RawEmbed = new("data-raw[a-z]*=\"[^\"]*\"", RegexOptions.Compiled);
    private static readonly Regex StyleBlock = new("<style>.*?</style>", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex ScriptBlock = new("<script>.*?</script>", RegexOptions.Compiled | RegexOptions.Singleline);

    private static string RenderedLog(string capture)
    {
        var html = LogHtmlRenderer.Render(capture, "t");
        return ScriptBlock.Replace(StyleBlock.Replace(RawEmbed.Replace(html, string.Empty), string.Empty), string.Empty);
    }

    public static TheoryData<string> Samples => new()
    {
        SampleLogs.TwoTransactions,
        SampleLogs.SoapTransaction,
        SampleLogs.Truncated,
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public void A_capture_renders_the_same_whichever_terminator_it_arrived_with(string text) =>
        Assert.Equal(RenderedLog(Crlf(text)), RenderedLog(Lf(text)));

    [Theory]
    [MemberData(nameof(Samples))]
    public void No_carriage_return_survives_into_a_rendered_line(string text) 
        => Assert.DoesNotContain('\r', RenderedLog(Crlf(text)));

    [Theory]
    // A capture is never empty in practice, but SplitLines is the first thing Render calls and these
    // are the shapes that used to be handled by Split('\n') plus a fix-up pass over every line.
    [InlineData("")]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    [InlineData("a\r\nb")]
    [InlineData("a\r\nb\r\n")]
    [InlineData("a\nb")]
    [InlineData("a")]
    public void Degenerate_input_does_not_throw(string text) =>
        Assert.NotNull(LogHtmlRenderer.Render(text, "t"));
}
