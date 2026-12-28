namespace RestApiCommunication.Attributes;
public class RestApiSoapSchemaAttribute(XNamespace nameSpace) : Attribute
{
    public XNamespace NameSpace { get; set; } = nameSpace;
}