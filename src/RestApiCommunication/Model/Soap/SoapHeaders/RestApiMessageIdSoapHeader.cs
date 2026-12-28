namespace RestApiCommunication.Model.Soap.SoapHeaders;
public class RestApiMessageIdSoapHeader(Guid? messageId = null) : IRestApiSoapHeader
{
    public Guid? MessageId { get; set; } = messageId ?? Guid.NewGuid();

    public string Username { get; set; }

    public XElement SerializeToXElement() 
        => new XElement(RestApiSoapConstants.Addressing + "MessageID", $"urn:uuid:{MessageId}");
}

public class RestApiSessionIdSoapHeader(string messageId = null) : IRestApiSoapHeader
{
    public string SessionId { get; set; } = messageId;

    public XElement SerializeToXElement() 
        => !string.IsNullOrEmpty(SessionId) ?
            new XElement(RestApiSoapConstants.Addressing + "SessionId", SessionId) :
            null;
}