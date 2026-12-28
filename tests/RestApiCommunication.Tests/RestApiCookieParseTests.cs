using System;
using RestApiCommunication.Model;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Covers <c>RestApiCookie.Parse</c>, which reads a Set-Cookie header by slicing rather than by nested
/// <c>Split</c> calls.
/// </summary>
public class RestApiCookieParseTests
{
    [Fact]
    public void Parses_capitalized_attribute_names()
    {
        // RFC 6265 attribute names are case-insensitive and real servers send them capitalized. The
        // parser lowercases the key for exactly this reason; a switch over a ReadOnlySpan<char> would
        // have matched its constant arms ORDINALLY and silently dropped every attribute here.
        var cookie = RestApiCookie.Parse("sid=abc123; Path=/api; Domain=.test.com; Secure; HttpOnly; Discard");

        Assert.Equal("sid", cookie.Name);
        Assert.Equal("abc123", cookie.Value);
        Assert.Equal("/api", cookie.Path);
        Assert.Equal(".test.com", cookie.Domain);
        Assert.True(cookie.Secure);
        Assert.True(cookie.HttpOnly);
        Assert.True(cookie.Discard);
    }

    [Fact]
    public void Parses_lowercase_attribute_names_identically()
    {
        var cookie = RestApiCookie.Parse("sid=abc123; path=/api; domain=.test.com; secure; httponly");

        Assert.Equal("/api", cookie.Path);
        Assert.Equal(".test.com", cookie.Domain);
        Assert.True(cookie.Secure);
        Assert.True(cookie.HttpOnly);
    }

    [Fact]
    public void Keeps_everything_after_the_first_equals_as_the_value() 
        => Assert.Equal("a=b=c==", RestApiCookie.Parse("token=a=b=c==").Value);

    [Fact]
    public void Tolerates_whitespace_around_separators()
    {
        var cookie = RestApiCookie.Parse("  sid=abc  ;  Path = /api  ;  Secure  ");

        Assert.Equal("sid", cookie.Name);
        Assert.Equal("abc", cookie.Value);
        Assert.Equal("/api", cookie.Path);
        Assert.True(cookie.Secure);
    }

    [Fact]
    public void A_valueless_attribute_leaves_its_value_null()
    {
        var cookie = RestApiCookie.Parse("sid=abc; Comment");

        Assert.Null(cookie.Comment);
        Assert.Equal("abc", cookie.Value);
    }

    [Fact]
    public void An_unknown_attribute_is_ignored() =>
        Assert.Equal("abc", RestApiCookie.Parse("sid=abc; SameSite=Lax; Max-Age=600").Value);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_input_yields_null(string header) => Assert.Null(RestApiCookie.Parse(header));

    [Fact]
    public void A_name_value_pair_without_an_equals_is_rejected() =>
        Assert.Throws<FormatException>(() => RestApiCookie.Parse("justaname; Path=/"));

    [Fact]
    public void An_empty_name_is_preserved_rather_than_rejected()
    {
        // "=value" split to ["", "value"] before and slices to the same now. Kept as a pinned
        // behaviour, not an endorsement — it is what callers downstream have always received.
        var cookie = RestApiCookie.Parse("=value");

        Assert.Equal(string.Empty, cookie.Name);
        Assert.Equal("value", cookie.Value);
    }
}
