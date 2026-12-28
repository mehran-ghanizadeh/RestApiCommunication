namespace RestApiCommunication.Model.Soap.SoapHeaders;
public class RestApiActionSoapHeader(XNamespace soapEnvNamespace, string action = null) : IRestApiSoapHeader
{
    private readonly XNamespace _addressingNamespace = RestApiSoapConstants.Addressing;

    public string Action { get; set; } = action;

    public RestApiActionSoapHeader(XNamespace soapEnvNamespace, XNamespace customAddressingNamespace, string action = null)
       : this(soapEnvNamespace, action)
    {
        _addressingNamespace = customAddressingNamespace;
    }

    public XElement SerializeToXElement() 
        => new XElement(_addressingNamespace + "Action",
            new XAttribute(soapEnvNamespace + "mustUnderstand", 1),
            Action
        );
}