using RestApiCommunication.Model.Soap;

namespace RestApiCommunication.Model;
public class RestApiSoapOptions
{
    public string Url { get; set; }
    public string BodyTagName { get; set; }
    public string CustomSoapEnvelopePrefix { get; set; } = "s";
    public List<XAttribute> CustomSoapEnvelopeAttributes { get; set; } = [];
    public string SoapAction { get; set; }
    public bool IncludeAlsoPublicFieldsInSerialization { get; set; }
    public bool UseDotNetBuiltInXmlSerializer { get; set; }
    public bool OmitXmlDeclaration { get; set; } = true;
    public bool PreserveWhiteSpaces { get; set; } = true;
    public string RequestNamespace { get; set; }
    public RestApiSoapVersion SoapVersion { get; set; } = RestApiSoapVersion.SoapV11;
    public List<IRestApiSoapHeader> Headers { get; set; } = [];
    public List<RestApiRequestSoapBodyExtObject> AdditionalObjectsToEmbedInBody { get; set; } = [];
    public XmlAttributeOverrides XmlAttributeOverrides { get; set; }
    public List<XmlQualifiedName> XmlNamespaces { get; set; } = [];
}