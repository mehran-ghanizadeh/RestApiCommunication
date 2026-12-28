namespace RestApiCommunication.Extensions;

public static class RestApiStringExtensions
{
    // FormatTextColumns lived here and column-aligned the Headers: section of every capture. Headers
    // are now written as "Name: Value" by RestApiHttpMessageExtensions.AppendHeaderLines, so this
    // project has no caller left.
    
    public static (string BaseUrl, string Query) SplitUrlParts(this string url)
    {
        var index = url.IndexOf('?');

        if (index >= 0)
            return (url.Substring(0, index), url.Substring(index + 1));

        return (url, string.Empty);
    }

    public static string EncodeUrl(this string plain) 
        => Convert.ToBase64String(Encoding.ASCII.GetBytes(plain));
}