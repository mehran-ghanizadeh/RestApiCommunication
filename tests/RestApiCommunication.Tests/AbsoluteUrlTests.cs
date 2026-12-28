using Newtonsoft.Json;
using RestApiCommunication.Client;
using RestApiCommunication.Serializing;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Covers <c>RestApiClientAbstractWrapper.AbsoluteUrl</c> — the four composition arms and the
/// rule that a URL is formatted only when arguments are passed.
/// </summary>
public class AbsoluteUrlTests
{
    // The wrapper is a plain abstract class: no options graph, no transport, no message inspector is
    // needed to exercise the URL logic. __SetEndPoint is the only thing a derived type must call.
    private sealed class Wrapper : RestApiClientAbstractWrapper
    {
        static Wrapper() => RestApiJsonSettings.Use(new JsonSerializerSettings());

        public Wrapper(string endPoint) => __SetEndPoint(endPoint);
    }

    private static string Build(string endPoint, string chunk, params string[] args) =>
        new Wrapper(endPoint).AbsoluteUrl(chunk, args);

    [Theory]
    [InlineData("https://api.test.com", "search", "https://api.test.com/search")]
    [InlineData("https://api.test.com/", "search", "https://api.test.com/search")]
    [InlineData("https://api.test.com/v2/", "search", "https://api.test.com/v2/search")]
    [InlineData("  https://api.test.com  ", "  search  ", "https://api.test.com/search")]
    [InlineData("https://api.test.com", null, "https://api.test.com")]
    [InlineData("https://api.test.com", "", "https://api.test.com")]
    [InlineData("https://api.test.com", "   ", "https://api.test.com")]
    public void Composes_the_endpoint_and_the_chunk(string endPoint, string chunk, string expected) =>
        Assert.Equal(expected, Build(endPoint, chunk));

    [Theory]
    [InlineData("http://other.test.com/x")]
    [InlineData("https://other.test.com/x")]
    [InlineData("HTTPS://other.test.com/x")]
    public void An_absolute_chunk_replaces_the_endpoint(string chunk) =>
        Assert.Equal(chunk, Build("https://api.test.com", chunk));

    [Fact]
    public void A_leading_space_on_the_chunk_does_not_produce_a_slash_prefixed_absolute_url() 
        => Assert.Equal("http://other.test.com/x", Build("https://api.test.com", " http://other.test.com/x"));

    // ---- the regression this class exists for -------------------------------------------------

    [Theory]
    [InlineData("search?filter={\"code\":\"IR\"}")]
    [InlineData("orders/{id}/detail")]
    [InlineData("graphql?query={hero{name}}")]
    [InlineData("report?range={0}")]
    public void Braces_survive_when_the_caller_passed_no_arguments(string chunk) 
        => Assert.Equal("https://api.test.com/" + chunk, Build("https://api.test.com", chunk));

    [Fact]
    public void Braces_are_still_placeholders_when_arguments_are_passed() =>
        Assert.Equal(
            "https://api.test.com/orders/42/detail",
            Build("https://api.test.com", "orders/{0}/detail", "42"));

    [Fact]
    public void Arguments_apply_to_an_absolute_chunk_too() =>
        Assert.Equal(
            "https://other.test.com/orders/42",
            Build("https://api.test.com", "https://other.test.com/orders/{0}", "42"));

    [Fact]
    public void Arguments_apply_to_a_bare_endpoint_too() =>
        Assert.Equal(
            "https://api.test.com/7",
            Build("https://api.test.com/{0}", null, "7"));
}
