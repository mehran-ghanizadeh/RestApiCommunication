using System.Collections.Generic;
using RestApiCommunication.Extensions;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Covers <c>RestApiReflectionExtensions.GetNormalizedTypeName</c>, which SOAP body and element names
/// are built from, and the per-Type cache now standing in front of it.
/// </summary>
public class NormalizedTypeNameTests
{
    private sealed class SampleRequest { }

    [Fact]
    public void Strips_the_arity_suffix_from_a_generic_type() 
        => Assert.Equal("List", new List<int>().GetNormalizedTypeName());

    [Fact]
    public void Leaves_a_plain_type_name_alone() =>
        Assert.Equal("SampleRequest", new SampleRequest().GetNormalizedTypeName());

    [Fact]
    public void Repeated_calls_return_the_very_same_string()
    {
        // Assert.Same, not Equal: this is what proves the cache is in front of the regex rather than
        // the pipeline running again per SOAP serialization.
        var first = new SampleRequest().GetNormalizedTypeName();
        var second = new SampleRequest().GetNormalizedTypeName();

        Assert.Same(first, second);
    }

    [Fact]
    public void Different_types_do_not_collide()
    {
        Assert.Equal("List", new List<int>().GetNormalizedTypeName());
        Assert.Equal("SampleRequest", new SampleRequest().GetNormalizedTypeName());
        Assert.Equal("Dictionary", new Dictionary<string, int>().GetNormalizedTypeName());
    }

    [Theory]
    [InlineData("Plain", "Plain")]
    [InlineData("List`1", "List")]
    [InlineData("Tuple`3", "Tuple")]
    [InlineData("_Leading", "_Leading")]
    [InlineData("With2Digits", "With2Digits")]
    public void Normalizes_a_raw_type_name(string raw, string expected) =>
        Assert.Equal(expected, RestApiReflectionExtensions.NormalizeTypeName(raw));
}
