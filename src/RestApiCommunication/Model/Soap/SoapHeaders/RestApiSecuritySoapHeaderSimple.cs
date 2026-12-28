namespace RestApiCommunication.Model.Soap.SoapHeaders;
public class RestApiSecuritySoapHeaderSimple : IRestApiSoapHeader
{
    protected readonly XNamespace xmlns = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd";
    protected readonly XNamespace wsse = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd";
    protected readonly XNamespace wsu = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-utility-1.0.xsd";

    public string Username { get; set; }
    public string Password { get; set; }

    public virtual XElement SerializeToXElement() 
        => new XElement(xmlns + "Security",
            new XElement(wsse + "UsernameToken",
                new XAttribute(XNamespace.Xmlns + "wsse", wsse.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "wsu", wsu.NamespaceName),
                new XElement(wsse + "Username", Username),
                new XElement(wsse + "Password", Password)
            )
        );
}