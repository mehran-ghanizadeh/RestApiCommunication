using System.Threading;
using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Extensions;

public static partial class TransmitExtensions
{
    public static TOutput SendObjectAsQueryStringReceiveAsJson<TInput, TOutput>(this TInput request, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
        where TInput : class
        where TOutput : class
    {
        var transmitOptionsClone = (RestApiTransmitOptions)transmitOptions.Clone(RestApiSerializerType.Json, RestApiContentType.Json);
        transmitOptionsClone.Serializer = RestApiSerializerType.QueryString; //override serializer to query string

        return request.SendObject<TInput, TOutput>(url, timeout, transmitOptionsClone);
    }

    public static Task<TOutput> SendObjectAsQueryStringReceiveAsJsonAsync<TInput, TOutput>(this TInput request, string url, RestApiTransmitAsyncOptions transmitOptions)
        where TInput : class
        where TOutput : class
    {
        var transmitOptionsClone = (RestApiTransmitAsyncOptions)transmitOptions.Clone(RestApiSerializerType.Json, RestApiContentType.Json);
        transmitOptionsClone.Serializer = RestApiSerializerType.QueryString; //override serializer to query string

        return request.SendObjectAsync<TInput, TOutput>(url, transmitOptionsClone);
    }

    public static TOutput SendDummyReceiveAsJson<TOutput>(this DummySerializable request, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
       where TOutput : class
    {
        var transmitOptionsClone = (RestApiTransmitOptions)transmitOptions.Clone(RestApiSerializerType.Json, RestApiContentType.Json);
        transmitOptionsClone.Serializer = RestApiSerializerType.QueryString; //override serializer to query string

        return request.SendObject<DummySerializable, TOutput>(url, timeout, transmitOptionsClone);
    }

    public static Task<TOutput> SendDummyReceiveAsJsonAsync<TOutput>(this DummySerializable request, string url, RestApiTransmitAsyncOptions transmitOptions)
        where TOutput : class
    {
        var transmitOptionsClone = (RestApiTransmitAsyncOptions)transmitOptions.Clone(RestApiSerializerType.Json, RestApiContentType.Json);
        transmitOptionsClone.Serializer = RestApiSerializerType.QueryString; //override serializer to query string

        return request.SendObjectAsync<DummySerializable, TOutput>(url, transmitOptionsClone);
    }
}