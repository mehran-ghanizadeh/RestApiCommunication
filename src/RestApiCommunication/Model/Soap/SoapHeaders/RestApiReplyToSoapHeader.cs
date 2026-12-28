namespace RestApiCommunication.Model.Soap.SoapHeaders;
public class RestApiReplyToSoapHeader(string replyTo = null) : IRestApiSoapHeader
{
    public string ReplyTo { get; set; } = replyTo;

    public XElement SerializeToXElement() 
        => new XElement(RestApiSoapConstants.Addressing + "ReplyTo", new XAttribute(XNamespace.Xmlns + "a", RestApiSoapConstants.Addressing.NamespaceName),
            new XElement(RestApiSoapConstants.Addressing + "Address", ReplyTo ?? RestApiSoapConstants.AddressingAnonymous)
        );
}