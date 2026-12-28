using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Extensions;
public static partial class TransmitExtensions
{
    public static TOutput SendObjectAsFormUrlEncodedReceiveAsJson<TInput, TOutput>(this TInput request, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
        where TInput : class 
        where TOutput : class 
    {
        var transmitOptionsClone = (RestApiTransmitOptions)transmitOptions.Clone(RestApiSerializerType.Json, RestApiContentType.Json);
        transmitOptionsClone.Serializer = RestApiSerializerType.FormUrlEncoded; //override serializer to query string
        transmitOptionsClone.RequestContentType = RestApiContentType.FormUrlEncoded;

        return SendObject<TInput, TOutput>(request, url, timeout, transmitOptionsClone);
    }

    public static Task<TOutput> SendObjectAsFormUrlEncodedReceiveAsJsonAsync<TInput, TOutput>(this TInput request, string url, RestApiTransmitAsyncOptions transmitOptions)
        where TInput : class 
        where TOutput : class 
    {
        var transmitOptionsClone = (RestApiTransmitAsyncOptions)transmitOptions.Clone(RestApiSerializerType.Json, RestApiContentType.Json);
        transmitOptionsClone.Serializer = RestApiSerializerType.FormUrlEncoded; //override serializer to query string
        transmitOptionsClone.RequestContentType = RestApiContentType.FormUrlEncoded;

        return SendObjectAsync<TInput, TOutput>(request, url, transmitOptionsClone);
    }
}