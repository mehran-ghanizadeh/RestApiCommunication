using RestApiCommunication.Extensions;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// <see cref="GraphQLStringExtensions.ToGraphQLString"/> escapes a value for interpolation INSIDE a
/// GraphQL string literal — the quotes stay in the caller's template, this only makes the bytes
/// between them safe.
///
/// The bug that prompted these tests: TravelgateX hands back an opaque <c>optionRefId</c> that embeds
/// the room description, and a Roibos description read
/// <c>TWO QUEEN PREMIUM ROOM - 60SQM/60"HDTV/MINIBAR/...</c>. Interpolated raw, the description's
/// double quote closed our literal at column 244, the parser read <c>HDTV</c> as a bare name, and hit
/// <c>/</c> at column 249 — the exact "Syntax Error: Unexpected character: /" TravelgateX returned.
///
/// The round-trip property is what matters: whatever the remote service gave us has to arrive back at the
/// remote service byte-for-byte, so escaping may never drop or rewrite a character.
/// </summary>
public class GraphQLStringEscapeTests
{
    [Fact]
    public void A_plain_value_is_unchanged() 
        => Assert.Equal("JP118497", "JP118497".ToGraphQLString());

    [Fact]
    public void A_double_quote_is_escaped() 
        => Assert.Equal("60SQM/60\\\"HDTV", "60SQM/60\"HDTV".ToGraphQLString());

    [Fact]
    public void A_backslash_is_escaped() 
        => Assert.Equal("a\\\\b", "a\\b".ToGraphQLString());

    [Fact]
    public void A_backslash_before_a_quote_does_not_double_escape_into_an_open_literal() 
        => Assert.Equal("\\\\\\\"", "\\\"".ToGraphQLString());

    [Theory]
    [InlineData("\n", "\\n")]
    [InlineData("\r", "\\r")]
    [InlineData("\t", "\\t")]
    [InlineData("\b", "\\b")]
    [InlineData("\f", "\\f")]
    public void The_named_control_escapes_are_used(string raw, string expected) 
        => Assert.Equal(expected, raw.ToGraphQLString());

    [Fact]
    public void A_control_character_without_a_named_escape_becomes_a_unicode_escape()
    {
        // GraphQL forbids a raw source character below U+0020 inside a string literal.
        Assert.Equal("a\\u0000b", "a\0b".ToGraphQLString());
        Assert.Equal("\\u001F", "".ToGraphQLString());
    }

    [Fact]
    public void A_forward_slash_is_left_alone() 
        => Assert.Equal("a/b+c=", "a/b+c=".ToGraphQLString());

    [Fact]
    public void Non_ascii_text_is_left_alone()
    {
        Assert.Equal("هتل پارس", "هتل پارس".ToGraphQLString());
        Assert.Equal("Hôtel Ibis Barcelona", "Hôtel Ibis Barcelona".ToGraphQLString());
    }

    [Fact]
    public void Null_becomes_empty_so_the_template_still_emits_a_valid_literal() 
        => Assert.Equal(string.Empty, ((string)null).ToGraphQLString());

    [Fact]
    public void The_reported_roibos_option_ref_id_survives_a_round_trip()
    {
        const string optionRefId =
            "33!~|z1# TWO QUEEN PREMIUM ROOM - 60SQM/60\"HDTV/MINIBAR/COFFEE-TEAFACILITY/SAFE!~|" +
            "IJn6ZruVCCp27t0VnxAfvIngUBo3Xj/CMDK8n58iHzZv7GEV+FN5QG!~|tOK!~|";

        var literal = $"\"{optionRefId.ToGraphQLString()}\"";

        // A GraphQL string literal is JSON-string compatible, so a JSON reader is a faithful parser
        // for this subset — it proves the remote service reads back exactly what we were handed.
        Assert.Equal(optionRefId, Newtonsoft.Json.JsonConvert.DeserializeObject<string>(literal));
    }
}
