using System.Xml;
using System.Xml.Linq;
using RestApiCommunication.Extensions;

namespace RestApiCommunication.Serializing.Serializers;
internal static class SoapEnvelopeCustomSerializer
{
    internal static string Serialize<T>(T obj, IRestApiTransmitOptions transmitOptions)
        where T : class
    {
        try
        {
            var soapOptions = transmitOptions.SoapOptions ??
                    throw new NotSupportedException("SoapOptions should not be null");

            var soapSchema = RestApiSoapConstants.GetSoapSchema(soapOptions.SoapVersion);

            switch (soapOptions.SoapVersion)
            {
                case RestApiSoapVersion.SoapV11:
                case RestApiSoapVersion.SoapV12:
                    {
                        var soapEnvelopePrefix = !string.IsNullOrEmpty(soapOptions.CustomSoapEnvelopePrefix) ? soapOptions.CustomSoapEnvelopePrefix : "s";
                        var element = new XElement(soapSchema + "Envelope",
                                new XAttribute(XNamespace.Xmlns + soapEnvelopePrefix, soapSchema.NamespaceName),
                                new XAttribute(XNamespace.Xmlns + "a", RestApiSoapConstants.Addressing.NamespaceName),

                                soapOptions.CustomSoapEnvelopeAttributes,

                                (soapOptions.Headers is not null) ?
                                new XElement(soapSchema + "Header",
                                    soapOptions.Headers?.Where(q => q is not null).Select(q => q.SerializeToXElement()).ToList()
                                ) : null,

                                new XElement(soapSchema + "Body",
                                    new XAttribute(XNamespace.Xmlns + "xsi", RestApiSoapConstants.SchemaInstance.NamespaceName),
                                    new XAttribute(XNamespace.Xmlns + "xsd", RestApiSoapConstants.XSD.NamespaceName),
                                    ContentsToBeIncluded(obj, soapOptions)
                                )
                            );

                        return element
                            .ToXDocument()
                            .SerializeAndSanitize();
                    }
                default:
                    {
                        return ContentsToBeIncluded(obj, soapOptions).FirstOrDefault()
                            .ToXDocument()
                            .SerializeAndSanitize();

                    }
            }
        }
        catch (Exception ex)
        {
            throw new RestApiSerializationException<T>(ex);
        }
    }

    internal static T Deserialize<T>(string serialized, IRestApiTransmitOptions transmitOptions)
        where T : class
    {
        try
        {
            var t = typeof(T);
            if (t.IsGenericType && t.GetGenericTypeDefinition().Equals(typeof(RestApiResponseSoapEnvelope<>)))
            {
                var tt = t.GetGenericArguments().FirstOrDefault();

                var soapSchema = RestApiSoapConstants.GetSoapSchema(transmitOptions.SoapOptions?.SoapVersion ?? RestApiSoapVersion.SoapV11);
                var xmlRootAttribute = new XmlRootAttribute("Envelope") { Namespace = soapSchema.NamespaceName };
                return (T)RestApiResponseSoapEnvelope.Deserialize(serialized, tt, xmlRootAttribute) ??
                    throw new ArgumentNullException("No response provided");
            }

            var xmlElement = XElement.Parse(serialized);
            return xmlElement.Name.LocalName.Equals("Envelope", StringComparison.OrdinalIgnoreCase) ?
                RestApiResponseSoapEnvelope<T>.Deserialize(serialized).Body?.Content ?? throw new ArgumentNullException("No response provided") :
                xmlElement.DeserializeXElement<T>();
        }
        catch (Exception ex)
        {
            // The inner is load-bearing, not decoration. the base client layer.SummariseFailureText refuses
            // this exception's own Message -- that message IS the vendor response, and the text it
            // produces is persisted to ErrorDetails -> CustomAirMessage and the
            // remote service error-history row -- so it walks past every RestApiException to the first FOREIGN
            // one and uses that. Discarding `ex` left nothing foreign to find: the walk ended on null and
            // the operator reconciling the order got the bare type name and no reason at all.
            // The parser's own message is what diagnosis needs and it reports STRUCTURE, not content --
            // "unexpected end of file", "start tag does not match end tag", with a line and position --
            // and SummariseFailureText bounds it to 300 characters on the way out.
            throw new RestApiDeserializationException<T>(serialized, ex);
        }
    }

    private static List<XElement> ContentsToBeIncluded<T>(T obj, RestApiSoapOptions soapOptions)
    {
        if (soapOptions?.UseDotNetBuiltInXmlSerializer ?? false)
            return obj.SerializeToXml(new XmlSerializerNamespaces([.. soapOptions.XmlNamespaces]), soapOptions);

        var typeName = soapOptions.BodyTagName ?? obj.GetNormalizedTypeName();
        var root = new XElement(typeName);

        var additionalObjects = soapOptions
            .AdditionalObjectsToEmbedInBody
            .SelectMany(q =>
            {
                var objNamespace = new XmlSerializerNamespaces([new XmlQualifiedName("ns1", q.NameSpacePrefix), .. soapOptions.XmlNamespaces]);
                var objExt = ((object)q.ExtObject);
                var element = new XElement(objExt.GetNormalizedTypeName());
                var x = objExt.SerializeToXml(element, objNamespace, soapOptions, false);
                x.ChangeNamespace(q.NameSpacePrefix);
                return x;
            })
            .ToList();

        var removeFlag = !(additionalObjects?.Any() ?? false);
        var namespaces = new XmlSerializerNamespaces([new XmlQualifiedName(removeFlag ? string.Empty : "ns2", soapOptions.RequestNamespace), .. soapOptions.XmlNamespaces]);
        if (obj is IRestApiSoapSerializable objx)
            return [objx.SerializeToXElement(), .. additionalObjects];
        var bodyXElement = obj.SerializeToXml(root, namespaces, soapOptions, removeFlag);
        bodyXElement.ChangeNamespace(soapOptions.RequestNamespace);

        return [.. bodyXElement, .. additionalObjects];
    }
}