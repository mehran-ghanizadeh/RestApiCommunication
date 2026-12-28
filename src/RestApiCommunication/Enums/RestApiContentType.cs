using RestApiCommunication.Attributes;

namespace RestApiCommunication.Enums;

public enum RestApiContentType
{
    [RestApiMimeType("text/plain")]
    None,

    [RestApiMimeType("*/*")]
    Any,

    [RestApiMimeType("application/octet-stream")]
    Binary,

    [RestApiMimeType("application/xml")]
    Xml,

    [RestApiMimeType("text/xml")]
    XmlText,

    [RestApiMimeType("application/soap+xml")]
    SoapXml,

    [RestApiMimeType("application/json")]
    Json,

    [RestApiMimeType("text/json")]
    JsonText,

    [RestApiMimeType("text/plain")]
    PlainText,

    [RestApiMimeType("text/html")]
    Html,

    [RestApiMimeType("application/x-www-form-urlencoded")]
    FormUrlEncoded,

    [RestApiMimeType("multipart/form-data")]
    FormMultiPart
}
