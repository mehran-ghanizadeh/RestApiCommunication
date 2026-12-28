using System.Xml.Linq;

namespace RestApiCommunication.Model.Soap;
public class RestApiResponseSoapBody<T>
    where T : class
{
    [XmlIgnore]
    public T Content
    {
        get
        {
            var typeT = typeof(T);

            var expectedNs = typeT.GetXmlRoot()?.Namespace ?? typeT.GetXmlType()?.Namespace;
            List<string> typeTNames = [typeT.GetXmlRoot()?.ElementName, typeT.GetXmlType()?.TypeName, typeT.Name];

            var match = XmlContent.DescendantsAndSelf()
                .FirstOrDefault(e =>
                    (typeTNames.Where(q => !string.IsNullOrEmpty(q)).Contains(e.Name.LocalName)) &&
                    (expectedNs is null || e.Name.Namespace == expectedNs));

            if (match is null)
            {
                match = XmlContent.DescendantsAndSelf()
                        .FirstOrDefault(e =>
                        (typeTNames.Where(q => !string.IsNullOrEmpty(q)).Contains(e.Name.LocalName)));

                // Re-home only the elements sharing the found element's namespace; preserve elements
                // that carry a distinct namespace (e.g. NDC augmentation nodes in their own namespace),
                // which a blanket ChangeNamespace would collapse and silently drop.
                match?.ChangeNamespacePreservingOtherNamespaces(expectedNs);
            }

            var ex = new InvalidOperationException($"Cannot find a <{string.Join(", ", typeTNames)}> element to deserialize.");
            return match is null ?
                throw RestApiSoapFaultException.RaiseAppropriateException(XmlContent.ToString(), new RestApiDeserializationException<T>(XmlContent.ToString(), ex), ex) :
                match.DeserializeXElement<T>(new XmlRootAttribute
                {
                    ElementName = match.Name.LocalName,
                    Namespace = match.Name.NamespaceName
                });
        }
    }

    [XmlAnyElement]
    public XElement XmlContent { get; set; }
}