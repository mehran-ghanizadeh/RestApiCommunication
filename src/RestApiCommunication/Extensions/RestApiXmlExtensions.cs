using System.Collections.Concurrent;
using RestApiCommunication.Serializing.XmlWriter;

namespace RestApiCommunication.Extensions;
public static class RestApiXmlExtensions
{
    private static readonly ConcurrentDictionary<Type, XmlSerializer> _serializerCache = new();
    private static readonly ConcurrentDictionary<(Type Type, string RootName, string RootNamespace, string RootDataType, bool RootIsNullable), XmlSerializer> _rootOverrideSerializerCache = new();

    private static XmlSerializer GetCachedSerializer(Type type) => _serializerCache.GetOrAdd(type, t => new XmlSerializer(t));

    /// <summary>
    /// Cached counterpart of the <c>XmlSerializer(Type, XmlAttributeOverrides)</c> constructor, which — unlike
    /// <c>(Type)</c> and <c>(Type, defaultNamespace)</c> — the framework does <b>not</b> cache: every call emits a
    /// fresh dynamic serialization assembly that can never be unloaded. Every SOAP response deserialization passes
    /// an <see cref="XmlRootAttribute"/> (see <c>RestApiResponseSoapEnvelope</c> / <c>RestApiResponseSoapBody</c>),
    /// so leaving this uncached leaked one assembly per response in hosts that run for weeks.
    /// <para>
    /// The overrides are a pure function of <paramref name="type"/> and the root attribute's four properties, so
    /// keying on those is exactly equivalent to rebuilding them on every call.
    /// </para>
    /// </summary>
    private static XmlSerializer GetCachedSerializer(Type type, XmlRootAttribute xmlRootAttribute) =>
        _rootOverrideSerializerCache.GetOrAdd(
            (type, xmlRootAttribute.ElementName, xmlRootAttribute.Namespace, xmlRootAttribute.DataType, xmlRootAttribute.IsNullable),
            _ =>
            {
                var overrides = new XmlAttributeOverrides();
                // Override root
                overrides.Add(type, new XmlAttributes { XmlRoot = xmlRootAttribute });

                // Override Body element
                var bodyAttrs = new XmlAttributes();
                bodyAttrs.XmlElements.Add(new XmlElementAttribute("Body") { Namespace = xmlRootAttribute.Namespace });
                overrides.Add(type, "Body", bodyAttrs);

                return new XmlSerializer(type, overrides);
            });

    public static T DeserializeXElement<T>(this XElement element, XmlRootAttribute xmlRootAttribute = null) => (T)element.DeserializeXElement(typeof(T), xmlRootAttribute);

    public static object DeserializeXElement(this XElement element, Type type, XmlRootAttribute xmlRootAttribute = null)
    {
        var xml = element.ToString();

        var serializer = xmlRootAttribute is null ?
            GetCachedSerializer(type) :
            GetCachedSerializer(type, xmlRootAttribute);

        using var reader = new StringReader(xml);
        return serializer.Deserialize(reader);
    }

    public static XDocument ToXDocument(this XElement element) => new(new XDeclaration("1.0", "UTF-8", "true"), element);

    /// <summary>
    /// The whole SOAP envelope as a string, with empty default-namespace declarations stripped.
    /// </summary>
    /// <remarks>
    /// <c>DisableFormatting</c>, not <c>SaveOptions.None</c> — LINQ to XML indents by default, and this
    /// is the second place XML picked up whitespace on its way out (the first being
    /// <see cref="Serializing.XmlWriter.RestApiXmlWriter"/>). The string is both the request body on the
    /// wire and the body written into the capture; the HTML viewer re-indents it for reading, so the
    /// padding was paid for twice and read nowhere.
    /// </remarks>
    public static string SerializeAndSanitize(this XDocument doc) => RegexHelper.Replace(doc.ToString(SaveOptions.DisableFormatting), @"[\s]*xmlns=\""\""[\s]*", string.Empty, RegexOptions.IgnoreCase | RegexOptions.Multiline);

    public static void ChangeNamespace(this List<XElement> elements, XNamespace newNamespace)
    {
        if (newNamespace is null || elements is null) return;

        foreach (var element in elements)
            element.ChangeNamespace(newNamespace, isRoot: true);
    }

    public static void ChangeNamespace(this XElement element, XNamespace newNamespace, bool isRoot = false)
    {
        if (element is null || newNamespace is null)
            return;

        // Change the element name
        element.Name = newNamespace + element.Name.LocalName;

        // Change attributes — re-add them without namespace (if needed)
        var oldAttributes = element.Attributes().ToList();
        element.RemoveAttributes();

        foreach (var attr in oldAttributes)
        {
            if (attr.IsNamespaceDeclaration)
                continue;

            // Keep the attribute's namespace if it had one
            var attrName = string.IsNullOrEmpty(attr.Name.NamespaceName) ?
                attr.Name.LocalName :
                attr.Name;

            element.SetAttributeValue(attrName, attr.Value);
        }

        // Declare the default namespace at the root element
        if (isRoot)
            element.SetAttributeValue("xmlns", newNamespace.NamespaceName);
        // Recursively apply to all child elements
        foreach (var child in element.Elements())
            child.ChangeNamespace(newNamespace, isRoot: false);
    }

    /// <summary>
    /// Re-homes <paramref name="element"/> and every descendant that currently shares the element's
    /// original namespace into <paramref name="newNamespace"/>, while leaving descendants that carry a
    /// <em>different</em> namespace untouched.
    /// <para>
    /// Unlike <see cref="ChangeNamespace(XElement, XNamespace, bool)"/> — which forces the whole subtree
    /// into a single namespace — this preserves legitimately distinct sub-namespaces. It exists for the
    /// SOAP response-recovery path (<c>RestApiResponseSoapBody.Content</c>): e.g. an NDC
    /// <c>AirShoppingRS</c> arrives with its main body unqualified but its augmentation nodes explicitly
    /// in a separate augmentation namespace. Collapsing everything into the expected namespace would
    /// silently strip that aug payload (fare keys, combinability, …) because it no longer binds to the
    /// aug-namespaced contract members.
    /// </para>
    /// </summary>
    public static void ChangeNamespacePreservingOtherNamespaces(this XElement element, XNamespace newNamespace)
    {
        if (element is null || newNamespace is null)
            return;

        element.ChangeNamespacePreservingOtherNamespaces(element.Name.Namespace, newNamespace, isRoot: true);
    }

    private static void ChangeNamespacePreservingOtherNamespaces(this XElement element, XNamespace originNamespace, XNamespace newNamespace, bool isRoot)
    {
        // Only re-home elements that live in the same namespace as the element being corrected;
        // descendants in a different (explicitly-declared) namespace keep theirs.
        if (element.Name.Namespace == originNamespace)
        {
            element.Name = newNamespace + element.Name.LocalName;

            var oldAttributes = element.Attributes().ToList();
            element.RemoveAttributes();

            foreach (var attr in oldAttributes)
            {
                if (attr.IsNamespaceDeclaration)
                    continue;

                var attrName = string.IsNullOrEmpty(attr.Name.NamespaceName) ?
                    attr.Name.LocalName :
                    attr.Name;

                element.SetAttributeValue(attrName, attr.Value);
            }

            if (isRoot)
                element.SetAttributeValue("xmlns", newNamespace.NamespaceName);
        }

        // Descend into every child regardless — a matching-namespace element may sit under a preserved one.
        foreach (var child in element.Elements())
            child.ChangeNamespacePreservingOtherNamespaces(originNamespace, newNamespace, isRoot: false);
    }

    private static readonly Type[] WriteTypes =
    [
        typeof(string),
        typeof(Enum),
        typeof(DateTime), typeof(DateTime?),
        typeof(DateTimeOffset), typeof(DateTimeOffset?),
        typeof(int), typeof(int?),
        typeof(decimal), typeof(decimal?),
        typeof(Guid), typeof(Guid?),
    ];

    public static bool IsSimpleType(this Type type) => type.IsPrimitive || WriteTypes.Contains(type);

    public static List<XElement> SerializeToXml(this object input) => input.SerializeToXml(null, null);
    public static List<XElement> SerializeToXml(this object input, XmlSerializerNamespaces namespaces, RestApiSoapOptions soapOptions = null) => input.SerializeToXml(null, namespaces, soapOptions);
    public static List<XElement> SerializeToXml(this object input, XElement root, XmlSerializerNamespaces namespaces = null, RestApiSoapOptions soapOptions = null, bool forceRemoveNamespace = false)
    {
        if (input is IRestApiSoapSerializable objx)
            return [objx.SerializeToXElement()];

        var t = input.GetType();
        if (t.IsArray || typeof(IEnumerable).IsAssignableFrom(t))
        {
            var elements = new List<XElement>();
            foreach (var item in (IEnumerable)input)
                elements.AddRange(item.SerializeToXml(root, soapOptions: soapOptions));

            return [.. elements];
        }

        var isSerializable = input.GetType().IsDefined(typeof(SerializableAttribute), false);
        if (isSerializable)
        {
            try { return [SerializeToXmlUsingXmlSerializer(input, root, namespaces, soapOptions, forceRemoveNamespace)]; }
            catch (Exception)
            {
                return input.SerializeToXmlUsingReflection(root, namespaces, soapOptions);
            }
        }

        return input.SerializeToXmlUsingReflection(root, null, soapOptions);
    }

    private static XElement SerializeToXmlUsingXmlSerializer(object input, XElement root, XmlSerializerNamespaces namespaces = null, RestApiSoapOptions soapOptions = null, bool forceRemoveNamespace = false)
    {
        forceRemoveNamespace = !forceRemoveNamespace ? (soapOptions?.OmitXmlDeclaration ?? true) : forceRemoveNamespace; //true if both forceRemove & OmitXmlDeclaration are removed

        var serializer = soapOptions?.XmlAttributeOverrides is null ?
            GetCachedSerializer(input.GetType()) :
            new XmlSerializer(input.GetType(), soapOptions.XmlAttributeOverrides);

        using var xmlWriter = new RestApiXmlWriter(soapOptions);
        serializer.Serialize(xmlWriter, input, namespaces);
        var restoredSpacesXml = xmlWriter.GetXml();

        var result = XDocument.Parse(restoredSpacesXml, LoadOptions.PreserveWhitespace).ProcessXml(root, forceRemoveNamespace);

        return forceRemoveNamespace ? StripAllNamespaces(result, soapOptions?.PreserveWhiteSpaces ?? true) : result;
    }

    private static XElement ProcessXml(this XDocument doc, XElement root, bool removeNamespace)
    {
        if (!removeNamespace || root is null)
            return doc.Root;

        doc.Root.Name = root.Name;
        foreach (var element in doc.Descendants())
            if (element != doc.Root && element.Name.Namespace != doc.Root.Name.Namespace)
                element.Attributes().Where(a => a.IsNamespaceDeclaration).Remove();

        return doc.Root;
    }

    private static List<XElement> SerializeToXmlUsingReflection(this object input, XElement root, XmlSerializerNamespaces namespaces = null, RestApiSoapOptions soapOptions = null)
    {
        if (input is null)
            return null;

        root ??= new XElement("Root");
        var rootElement = new XElement(root);

        var type = input.GetType();

        var members = ReflectionCache.GetCachedProperties(type).Cast<MemberInfo>();

        if (soapOptions?.IncludeAlsoPublicFieldsInSerialization ?? false)
            members = members.Concat(ReflectionCache.GetCachedFields(type).Cast<MemberInfo>());

        foreach (var member in members)
        {
            var value = GetMemberValue(member, input);
            var name = XmlConvert.EncodeName(member.Name);

            if (value is not null)
            {
                var memberType = GetMemberType(member);

                // Handle lists and arrays
                if (typeof(IEnumerable).IsAssignableFrom(memberType) && memberType != typeof(string))
                {
                    var listElement = new XElement(member.Name);
                    foreach (var item in (IEnumerable)value)
                    {
                        listElement.Add(item.SerializeToXml());
                    }
                    rootElement.Add(listElement);
                }
                // Handle DateTime
                else if (memberType == typeof(DateTime))
                {
                    rootElement.Add(new XElement(member.Name, ((DateTime)value).ToString("o"))); // ISO 8601 format
                }
                // Handle nullable types
                else if (Nullable.GetUnderlyingType(memberType) is not null)
                {
                    rootElement.Add(new XElement(member.Name, value.ToString()));
                }
                // Handle nested objects
                else if (memberType.IsClass && memberType != typeof(string))
                {
                    var children = value.SerializeToXml(new XElement(root.Name.Namespace + name), soapOptions: soapOptions);
                    foreach (var child in children)
                    {
                        rootElement.Add(child);
                    }
                }
                // Handle simple types
                else
                {
                    // Ordinal: the bare overload is culture-sensitive, so the suffix test went through
                    // ICU on every simple member of every serialized object.
                    // The Replace below is deliberately left as-is even though it strips EVERY occurrence
                    // rather than the suffix ("AttributeValueAttribute" -> "Value", not "AttributeValue").
                    // Narrowing it to a suffix trim would change the element/attribute names on the wire
                    // for any such member, which is a remote-service-visible payload change, not a cleanup.
                    if (name.EndsWith("Attribute", StringComparison.Ordinal))
                    {
                        rootElement.SetAttributeValue(name.Replace("Attribute", ""), value);
                    }
                    else
                    {
                        rootElement.Add(new XElement(name, value));
                    }
                }
            }
        }

        return [rootElement];
    }

    public static XElement StripAllNamespaces(XElement source, bool preserveWhiteSpaces = true)
    {
        var stripped = new XElement(source.Name.LocalName);

        // Copy attributes without namespace
        foreach (var attr in source.Attributes())
        {
            if (!attr.IsNamespaceDeclaration && attr.Name.Namespace == XNamespace.None)
            {
                stripped.Add(new XAttribute(attr.Name.LocalName, attr.Value));
            }
        }

        // Process content (elements, text, etc.)
        foreach (var node in source.Nodes())
        {
            switch (node)
            {
                case XElement childElement:
                    stripped.Add(StripAllNamespaces(childElement, preserveWhiteSpaces));
                    break;
                case XText textNode:
                    // Optionally skip insignificant whitespace
                    if (preserveWhiteSpaces || !string.IsNullOrWhiteSpace(textNode.Value))
                        stripped.Add(new XText(textNode.Value));
                    break;
                case XComment commentNode:
                    stripped.Add(new XComment(commentNode.Value));
                    break;
                    // Handle more node types if needed (CDATA, PI, etc.)
            }
        }

        return stripped;
    }


    static object GetMemberValue(MemberInfo member, object obj) => member switch
    {
        PropertyInfo prop => prop.GetValue(obj),
        FieldInfo field => field.GetValue(obj),
        _ => throw new NotSupportedException("Unsupported member type")
    };

    static Type GetMemberType(MemberInfo member) => member switch
    {
        PropertyInfo prop => prop.PropertyType,
        FieldInfo field => field.FieldType,
        _ => throw new NotSupportedException("Unsupported member type")
    };
}