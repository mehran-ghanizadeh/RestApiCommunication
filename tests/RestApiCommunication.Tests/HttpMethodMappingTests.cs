using System.Globalization;
using System.Net.Http;
using System.Threading;
using RestApiCommunication.Enums;
using RestApiCommunication.Extensions;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Covers <c>RestApiMapperExtensions.ToInternalHttpMethod</c>: the verb table, the reuse of the
/// framework's cached <see cref="HttpMethod"/> singletons, and the culture bug the old
/// <c>method.ToString().ToUpper()</c> form carried.
/// </summary>
public class HttpMethodMappingTests
{
    [Theory]
    [InlineData(RestApiMethod.Get, "GET")]
    [InlineData(RestApiMethod.Post, "POST")]
    [InlineData(RestApiMethod.Put, "PUT")]
    [InlineData(RestApiMethod.Delete, "DELETE")]
    [InlineData(RestApiMethod.Head, "HEAD")]
    [InlineData(RestApiMethod.Options, "OPTIONS")]
    [InlineData(RestApiMethod.Trace, "TRACE")]
    [InlineData(RestApiMethod.Patch, "PATCH")]
    [InlineData(RestApiMethod.Merge, "MERGE")]
    [InlineData(RestApiMethod.Copy, "COPY")]
    [InlineData(RestApiMethod.Search, "SEARCH")]
    public void Every_verb_maps_to_its_uppercase_token(RestApiMethod method, string expected) =>
        Assert.Equal(expected, method.ToInternalHttpMethod().Method);

    [Fact]
    public void Standard_verbs_reuse_the_framework_singletons()
    {
        Assert.Same(HttpMethod.Get, RestApiMethod.Get.ToInternalHttpMethod());
        Assert.Same(HttpMethod.Post, RestApiMethod.Post.ToInternalHttpMethod());
        Assert.Same(HttpMethod.Put, RestApiMethod.Put.ToInternalHttpMethod());
        Assert.Same(HttpMethod.Delete, RestApiMethod.Delete.ToInternalHttpMethod());
        Assert.Same(HttpMethod.Head, RestApiMethod.Head.ToInternalHttpMethod());
        Assert.Same(HttpMethod.Options, RestApiMethod.Options.ToInternalHttpMethod());
        Assert.Same(HttpMethod.Trace, RestApiMethod.Trace.ToInternalHttpMethod());
        Assert.Same(HttpMethod.Patch, RestApiMethod.Patch.ToInternalHttpMethod());
    }

    [Theory]
    [InlineData(RestApiMethod.Merge)]
    [InlineData(RestApiMethod.Copy)]
    [InlineData(RestApiMethod.Search)]
    public void Non_standard_verbs_are_cached_here_instead(RestApiMethod method) 
        => Assert.Same(method.ToInternalHttpMethod(), method.ToInternalHttpMethod());

    [Fact]
    public void Options_is_not_mangled_by_a_turkish_culture()
    {
        // The old form was method.ToString().ToUpper() — CURRENT culture — and "Options" contains an
        // 'i', so under tr-TR it produced "OPTİONS" (U+0130 dotted capital I), which is not a valid
        // HTTP token and throws in the HttpMethod constructor.
        //
        // Run on a dedicated thread: CultureInfo.CurrentCulture is ambient, and leaking tr-TR into a
        // test running in parallel would break culture-sensitive assertions elsewhere in the assembly.
        string verb = null;
        var thread = new Thread(() =>
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            verb = RestApiMethod.Options.ToInternalHttpMethod().Method;
        });

        thread.Start();
        thread.Join();

        Assert.Equal("OPTIONS", verb);
    }
}
