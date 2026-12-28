using RestApiCommunication.Extensions;

namespace RestApiCommunication.Model.Soap;
[XmlRoot("Envelope", Namespace = "http://schemas.xmlsoap.org/soap/envelope/")]
public class RestApiResponseSoapEnvelope<T>
    where T : class
{
    [XmlAnyElement]
    public XElement Header { get; set; }

    public RestApiResponseSoapBody<T> Body { get; set; }

    public static RestApiResponseSoapEnvelope<T> Deserialize(string xml)
    {
        var xmlElement = XElement.Parse(xml);
        return xmlElement.DeserializeXElement<RestApiResponseSoapEnvelope<T>>();
    }
}

public class RestApiResponseSoapEnvelope
{
    public static object Deserialize(string xml, Type t, XmlRootAttribute xmlRootAttribute = null)
    {
        var xmlElement = XElement.Parse(xml);
        var restApiResponseSoapEnvelopeOfT = typeof(RestApiResponseSoapEnvelope<>).MakeGenericType(t);
        return xmlElement.DeserializeXElement(restApiResponseSoapEnvelopeOfT, xmlRootAttribute);
    }
}