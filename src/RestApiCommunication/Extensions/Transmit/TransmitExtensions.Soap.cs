using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Extensions;
public static partial class TransmitExtensions
{
    #region SoapEnvelope [text/xml]

    public static RestApiResponseSoapEnvelope<TOutput> SendObjectAsSoapMessage<TInput, TOutput>(this TInput request, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
       where TInput : class
       where TOutput : class
    {
        var soapVersion = transmitOptions.SoapOptions?.SoapVersion ?? RestApiSoapVersion.SoapV11;
        var contentType = soapVersion switch
        {
            RestApiSoapVersion.SoapV12 => RestApiContentType.SoapXml,
            _ => RestApiContentType.XmlText
        };
        var transmitOptionsClone = (RestApiTransmitOptions)transmitOptions.Clone(RestApiSerializerType.SoapEnvelope, contentType);
        return SendObject<TInput, RestApiResponseSoapEnvelope<TOutput>>(request, url, timeout, transmitOptionsClone);
    }

    public static Task<RestApiResponseSoapEnvelope<TOutput>> SendObjectAsSoapMessageAsync<TInput, TOutput>(this TInput request, string url, RestApiTransmitAsyncOptions transmitOptions)
        where TInput : class
        where TOutput : class
    {
        var soapVersion = transmitOptions.SoapOptions?.SoapVersion ?? RestApiSoapVersion.SoapV11;
        var contentType = soapVersion switch
        {
            RestApiSoapVersion.SoapV12 => RestApiContentType.SoapXml,
            _ => RestApiContentType.XmlText
        };
        var transmitOptionsClone = (RestApiTransmitAsyncOptions)transmitOptions.Clone(RestApiSerializerType.SoapEnvelope, contentType);
        return SendObjectAsync<TInput, RestApiResponseSoapEnvelope<TOutput>>(request, url, transmitOptionsClone);
    }

    public static TOutput SendObjectAsSoapContent<TInput, TOutput>(this TInput request, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
     where TInput : class
     where TOutput : class
    {
        var soapVersion = transmitOptions.SoapOptions?.SoapVersion ?? RestApiSoapVersion.SoapV11;
        var contentType = soapVersion switch
        {
            RestApiSoapVersion.SoapV12 => RestApiContentType.SoapXml,
            _ => RestApiContentType.XmlText
        };
        var transmitOptionsClone = (RestApiTransmitOptions)transmitOptions.Clone(RestApiSerializerType.SoapEnvelope, contentType);
        return SendObject<TInput, TOutput>(request, url, timeout, transmitOptionsClone);
    }

    public static Task<TOutput> SendObjectAsSoapContentAsync<TInput, TOutput>(this TInput request, string url, RestApiTransmitAsyncOptions transmitOptions)
        where TInput : class
        where TOutput : class
    {
        var soapVersion = transmitOptions.SoapOptions?.SoapVersion ?? RestApiSoapVersion.SoapV11;
        var contentType = soapVersion switch
        {
            RestApiSoapVersion.SoapV12 => RestApiContentType.SoapXml,
            _ => RestApiContentType.XmlText
        };
        var transmitOptionsClone = (RestApiTransmitAsyncOptions)transmitOptions.Clone(RestApiSerializerType.SoapEnvelope, contentType);
        return SendObjectAsync<TInput, TOutput>(request, url, transmitOptionsClone);
    }

    #endregion SoapEnvelope [text/xml]
}