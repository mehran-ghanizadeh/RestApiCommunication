using System.Collections.Concurrent;
using System.Xml.Linq;
using RestApiCommunication.Serializing.XmlWriter;

namespace RestApiCommunication.Serializing.Serializers;
internal static class XmlCustomSerializer
{
    private static readonly ConcurrentDictionary<Type, XmlSerializer> _serializerCache = new();

    private static XmlSerializer GetSerializer(Type type) => _serializerCache.GetOrAdd(type, t => new XmlSerializer(t));

    internal static string Serialize<T>(T obj, IRestApiTransmitOptions transmitOptions)
    {
        var ns = new XmlSerializerNamespaces();
        var serializer = GetSerializer(typeof(T));

        var soapOptions = transmitOptions.SoapOptions;
        using var xmlWriter = new RestApiXmlWriter(soapOptions);
        serializer.Serialize(xmlWriter, obj, ns);
        return xmlWriter.GetXml();
    }

    internal static T Deserialize<T>(string serialized, IRestApiTransmitOptions transmitOptions) 
        => (T)GetSerializer(typeof(T)).Deserialize(new StringReader(serialized));
}