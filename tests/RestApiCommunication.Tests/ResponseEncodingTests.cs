using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using RestApiCommunication.Extensions;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Covers <c>RestApiBaseTransmitOptions.ResponseEncoding</c> — the opt-in override that forces how a
/// response body is decoded, added for Jazeera_old's BookingDetails endpoint, which returns
/// windows-1256 Arabic <b>without declaring a charset</b>.
/// </summary>
/// <remarks>
/// These tests use Latin1 rather than windows-1256 for one practical reason: the shared framework
/// ships only UTF-*/ASCII/Latin1, and code pages arrive via <c>CodePagesEncodingProvider</c>, which
/// this test project cannot reach (nothing here registers <c>CodePagesEncodingProvider</c>). Latin1 exercises the identical decode path: its bytes for
/// accented characters are single high bytes that fail UTF-8 validation, exactly like 1256 Arabic.
/// </remarks>
public class ResponseEncodingTests
{
    // 0xE9 is 'é' in Latin1 and an invalid UTF-8 sequence on its own — the same shape as a 1256 byte.
    private const string LegacyText = "café";

    private static HttpContent Content(byte[] bytes, string declaredCharset)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json")
        {
            CharSet = declaredCharset,
        };
        return content;
    }

    [Fact]
    public async Task Override_DecodesBytesThatTheFallbackWouldGetWrong()
    {
        var bytes = Encoding.Latin1.GetBytes(LegacyText);

        // No declared charset: exactly the Jazeera_old case.
        var decoded = await Content(bytes, declaredCharset: null)
            .GetContentAsStringAsync(Encoding.Latin1);

        Assert.Equal(LegacyText, decoded);
    }

    [Fact]
    public async Task WithoutOverride_UndeclaredLegacyBytes_AreNotRecovered()
    {
        // This is the failure the override exists to prevent, pinned so nobody "simplifies" it away:
        // with no declared charset the decode falls back to UTF-8, and these bytes are not valid UTF-8.
        var bytes = Encoding.Latin1.GetBytes(LegacyText);

        var decoded = await Content(bytes, declaredCharset: null)
            .GetContentAsStringAsync();

        Assert.NotEqual(LegacyText, decoded);
    }

    [Fact]
    public async Task NoOverride_StillHonoursADeclaredCharset()
    {
        // Regression guard: the override defaults to null and must not disturb the normal path.
        var bytes = Encoding.Latin1.GetBytes(LegacyText);

        var decoded = await Content(bytes, declaredCharset: "iso-8859-1")
            .GetContentAsStringAsync();

        Assert.Equal(LegacyText, decoded);
    }

    [Fact]
    public async Task Override_WinsOverADeclaredCharset()
    {
        // The override is absolute by design: it is set only where the declared value is known to lie.
        var bytes = Encoding.Latin1.GetBytes(LegacyText);

        var decoded = await Content(bytes, declaredCharset: "utf-8")
            .GetContentAsStringAsync(Encoding.Latin1);

        Assert.Equal(LegacyText, decoded);
    }

    [Fact]
    public async Task NoOverride_StillPrefersUtf8WhenTheBytesAreValidUtf8()
    {
        // The pre-existing protection against a server mis-stamping a single-byte charset on UTF-8
        // bytes has to survive: declared says Latin1, the bytes are really UTF-8, UTF-8 must win.
        const string persian = "خطای داخلی سرور";
        var bytes = Encoding.UTF8.GetBytes(persian);

        var decoded = await Content(bytes, declaredCharset: "iso-8859-1")
            .GetContentAsStringAsync();

        Assert.Equal(persian, decoded);
    }
}
