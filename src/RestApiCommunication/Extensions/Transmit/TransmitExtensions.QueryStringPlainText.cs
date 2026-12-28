using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Extensions;
public static partial class TransmitExtensions
{
    public static string SendObjectAsQueryStringReceiveAsPlainText<TInput>(this TInput request, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
       where TInput : class
    {
        var transmitOptionsClone = (RestApiTransmitOptions)transmitOptions.Clone(RestApiSerializerType.QueryString, RestApiContentType.None);

        string response = null;
        transmitOptionsClone.Deserializer = RestApiSerializerType.None;
        transmitOptionsClone.CustomActionBeforeDeserialization = (rs => { response = rs.Content; });
        _ = SendObject<TInput, DummySerializable>(request, url, timeout, transmitOptionsClone);

        return response;
    }


    public static async Task<string> SendObjectAsQueryStringReceiveAsPlainTextAsync<TInput>(this TInput request, string url, RestApiTransmitAsyncOptions transmitOptions)
        where TInput : class
    {
        var transmitOptionsClone = (RestApiTransmitAsyncOptions)transmitOptions.Clone(RestApiSerializerType.QueryString, RestApiContentType.None);

        string response = null;
        transmitOptionsClone.Deserializer = RestApiSerializerType.None; 
        transmitOptionsClone.CustomActionBeforeDeserialization = (rs => { response = rs.Content; });
        _ = await SendObjectAsync<TInput, DummySerializable>(request, url, transmitOptionsClone);

        return response;
    }
}