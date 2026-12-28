namespace RestApiCommunication.Model.Soap.SoapHeaders;
public class RestApiToSoapHeader(XNamespace soapEnvNamespace, string toUrl = null) : IRestApiSoapHeader
{
    public string ToUrl { get; set; } = toUrl;

    public XElement SerializeToXElement() 
        => new XElement(RestApiSoapConstants.Addressing + "To",
                        new XAttribute(soapEnvNamespace + "mustUnderstand", 1),
                        ToUrl
                    );
}