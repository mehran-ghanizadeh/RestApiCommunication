using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Extensions;

public static partial class TransmitExtensions
{
    public static TOutput SendObjectAsJsonText<TInput, TOutput>(this TInput request, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
        where TInput : class
        where TOutput : class
    {
        var transmitOptionsClone = (RestApiTransmitOptions)transmitOptions.Clone(RestApiSerializerType.Json, RestApiContentType.JsonText);
        return request.SendObject<TInput, TOutput>(url, timeout, transmitOptionsClone);
    }

    public static Task<TOutput> SendObjectAsJsonTextAsync<TInput, TOutput>(this TInput request, string url, RestApiTransmitAsyncOptions transmitOptions)
        where TInput : class
        where TOutput : class
    {
        var transmitOptionsClone = (RestApiTransmitAsyncOptions)transmitOptions.Clone(RestApiSerializerType.Json, RestApiContentType.JsonText);
        return request.SendObjectAsync<TInput, TOutput>(url, transmitOptionsClone);
    }
}