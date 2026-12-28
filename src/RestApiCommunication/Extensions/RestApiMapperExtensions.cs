namespace RestApiCommunication.Extensions;
public static class RestApiMapperExtensions
{
    // HttpMethod exposes a cached singleton per standard verb; the old form built a fresh HttpMethod on
    // every request from method.ToString().ToUpper(). ToUpper() is also CURRENT-CULTURE: RestApiMethod
    // .Options contains an 'i', so on a tr-TR host it uppercased to "OPTİONS" (dotted capital I), which
    // is not a valid HTTP token and fails in the HttpMethod constructor. Same failure family as the
    // ContentEncoding "gzip" compare documented in RestApiHttpMessageExtensions.
    //
    // MERGE, COPY and SEARCH have no framework static, so they are cached here instead.
    private static readonly HttpMethod MergeMethod = new("MERGE");
    private static readonly HttpMethod CopyMethod = new("COPY");
    private static readonly HttpMethod SearchMethod = new("SEARCH");

    internal static HttpMethod ToInternalHttpMethod(this RestApiMethod method) => method switch
    {
        RestApiMethod.Get => HttpMethod.Get,
        RestApiMethod.Post => HttpMethod.Post,
        RestApiMethod.Put => HttpMethod.Put,
        RestApiMethod.Delete => HttpMethod.Delete,
        RestApiMethod.Head => HttpMethod.Head,
        RestApiMethod.Options => HttpMethod.Options,
        RestApiMethod.Trace => HttpMethod.Trace,
        RestApiMethod.Patch => HttpMethod.Patch,
        RestApiMethod.Merge => MergeMethod,
        RestApiMethod.Copy => CopyMethod,
        RestApiMethod.Search => SearchMethod,

        // An undefined enum value kept its old meaning rather than throwing: the numeric name, uppercased.
        // Invariant here, so the arm that exists to preserve behaviour cannot reintroduce the culture bug.
        _ => new HttpMethod(method.ToString().ToUpperInvariant())
    };

    internal static string ToInternalContentType(this RestApiContentType contentType)
        => contentType.GetAttributeOfType<RestApiMimeTypeAttribute>()?.MimeType ??
           RestApiContentType.PlainText.GetAttributeOfType<RestApiMimeTypeAttribute>().MimeType;
}
