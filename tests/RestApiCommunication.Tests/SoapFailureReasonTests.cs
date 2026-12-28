using System;
using RestApiCommunication.Enums;
using RestApiCommunication.Exceptions;
using RestApiCommunication.Model.TransmitOptions;
using RestApiCommunication.Serializing;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Covers the one thing a SOAP parse failure has to carry: a reason the operator can read.
/// </summary>
/// <remarks>
/// <c>the base client layer.SummariseFailureText</c> deliberately refuses
/// <c>RestApiDeserializationException&lt;T&gt;.Message</c> — that message IS the vendor response, and the
/// text it produces is persisted to <c>ErrorDetails</c> → <c>CustomAirMessage</c> and the
/// remote service error-history row, so a raw body there reaches an admin datatable. Instead it walks past
/// every <c>RestApiException</c> in the chain and uses the first FOREIGN exception's message.
/// <para>
/// That walk needs something foreign to find. <c>SoapEnvelopeCustomSerializer</c> discarded the parse
/// exception it caught, so the chain was deserialization-exception all the way down and the walk ended on
/// <c>null</c> — leaving the operator the bare type name and nothing about what broke. The XML parser's own
/// message ("unexpected end of file", "start tag does not match end tag", with a line and position) is
/// exactly the fact diagnosis needs, and it reports structure rather than content.
/// </para>
/// </remarks>
public class SoapFailureReasonTests
{
    private sealed class Reply
    {
        public string status { get; set; }
    }

    /// <summary>A gateway page that is not well-formed XML: the tags never close.</summary>
    private const string UnclosedGatewayPage = "<html><body>gateway-secret-detail";

    private static RestApiTransmitOptions SoapOptions() => new(null)
    {
        Deserializer = RestApiSerializerType.SoapEnvelope,
        ThrowErrorOnDeserializationError = true
    };

    /// <summary>
    /// Walks the chain the way <c>SummariseFailureText</c> does: past our own wrappers, to the first
    /// exception we did not raise ourselves.
    /// </summary>
    private static Exception FirstForeign(Exception ex)
    {
        Exception foreign = ex;
        while (foreign is RestApiException)
            foreign = foreign.InnerException;

        return foreign;
    }

    [Fact]
    public void A_soap_parse_failure_carries_the_parser_reason_as_a_foreign_exception()
    {
        var ex = Assert.ThrowsAny<RestApiException>(
            () => RestApiSerializeHelper.Deserialize<Reply>(SoapOptions(), UnclosedGatewayPage));

        var foreign = FirstForeign(ex);

        // Without the inner, this is null and the operator's detail degrades to the bare type name.
        Assert.NotNull(foreign);
        Assert.False(string.IsNullOrWhiteSpace(foreign.Message));
    }

    [Fact]
    public void The_reason_describes_the_structure_and_not_the_body()
    {
        var ex = Assert.ThrowsAny<RestApiException>(
            () => RestApiSerializeHelper.Deserialize<Reply>(SoapOptions(), UnclosedGatewayPage));

        // The parser names the elements it could not close, which is structure. The text content of the
        // page — where a token or a passenger detail would sit — must not travel into the summary.
        Assert.DoesNotContain("gateway-secret-detail", FirstForeign(ex).Message, StringComparison.Ordinal);
    }
}
