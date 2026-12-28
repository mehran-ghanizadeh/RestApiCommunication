namespace RestApiCommunication.Model;
public class RestApiHeader(string name, string value)
{
    public string Name { get; set; } = name;
    public string Value { get; set; } = value;
}

public class RestApiHeaderContentType(string value)
    : RestApiHeader("Content-Type", value) { }

public class RestApiHeaderUserAgent(string value)
    : RestApiHeader("User-Agent", value) { }

public class RestApiHeaderSoapAction(string value)
    : RestApiHeader("SOAPAction", value) { }

public class RestApiHeaderXAuthToken(string value)
    : RestApiHeader("X-Auth-Token", value) { }

public class RestApiHeaderAcceptEncoding(string[] value) 
    : RestApiHeader("Accept-Encoding", string.Join(", ", value))
{
    public RestApiHeaderAcceptEncoding(string value) : this([value]) { }
    public static RestApiHeaderAcceptEncoding Default => new (["gzip", "deflate"]);
}