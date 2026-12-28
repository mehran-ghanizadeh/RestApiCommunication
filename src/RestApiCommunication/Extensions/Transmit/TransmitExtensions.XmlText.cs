using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Extensions;
public static partial class TransmitExtensions
{
    #region XmlText [text/xml]

    public static TOutput SendObjectAsXmlText<TInput, TOutput>(this TInput request, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
       where TInput : class 
       where TOutput : class 
    {
        var transmitOptionsClone = (RestApiTransmitOptions)transmitOptions.Clone(RestApiSerializerType.Xml, RestApiContentType.XmlText);
        return SendObject<TInput, TOutput>(request, url, timeout, transmitOptionsClone);
    }

    public static Task<TOutput> SendObjectAsXmlTextAsync<TInput, TOutput>(this TInput request, string url, RestApiTransmitAsyncOptions transmitOptions)
        where TInput : class 
        where TOutput : class 
    {
        var transmitOptionsClone = (RestApiTransmitAsyncOptions)transmitOptions.Clone(RestApiSerializerType.Xml, RestApiContentType.XmlText);
        return SendObjectAsync<TInput, TOutput>(request, url, transmitOptionsClone);
    }

    #endregion XmlText [text/xml]
}