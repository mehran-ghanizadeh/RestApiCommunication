namespace RestApiCommunication.Attributes;
public class RestApiMimeTypeAttribute(string mimeType) : Attribute
{
    public string MimeType { get; set; } = mimeType;
}
