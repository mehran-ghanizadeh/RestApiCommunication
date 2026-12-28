using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Extensions;
public static partial class TransmitExtensions
{
    public static TOutput SendObjectAsQueryStringReceiveAsJsonText<TInput, TOutput>(this TInput request, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
        where TInput : class 
        where TOutput : class 
    {
        var transmitOptionsClone = (RestApiTransmitOptions)transmitOptions.Clone(RestApiSerializerType.Json, RestApiContentType.JsonText);
        transmitOptionsClone.Serializer = RestApiSerializerType.QueryString; //override serializer to query string

        return SendObject<TInput, TOutput>(request, url, timeout, transmitOptionsClone);
    }

    public static Task<TOutput> SendObjectAsQueryStringReceiveAsJsonTextAsync<TInput, TOutput>(this TInput request, string url, RestApiTransmitAsyncOptions transmitOptions)
        where TInput : class 
        where TOutput : class 
    {
        var transmitOptionsClone = (RestApiTransmitAsyncOptions)transmitOptions.Clone(RestApiSerializerType.Json, RestApiContentType.JsonText);
        transmitOptionsClone.Serializer = RestApiSerializerType.QueryString; //override serializer to query string

        return SendObjectAsync<TInput, TOutput>(request, url, transmitOptionsClone);
    }
}