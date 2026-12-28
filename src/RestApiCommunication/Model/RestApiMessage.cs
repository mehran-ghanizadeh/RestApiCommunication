using RestApiCommunication.Model;

namespace RestApiCommunication.Model;
#nullable enable
public class RestApiMessage
{
    public Encoding? Encoding { get; set; }
    public string? Content { get; set; }
    public HttpContent? CustomHttpContent { get; set; }
    public RestApiHeaderCollection Headers { get; set; } = [];
}