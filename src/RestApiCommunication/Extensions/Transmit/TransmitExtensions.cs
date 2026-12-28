using RestApiCommunication.Model.Delegates;
using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Extensions;
public static partial class TransmitExtensions
{
    #region Base

    public static TOutput SendObject<TInput, TOutput>(this TInput request, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
        where TInput : class
        where TOutput : class
    {
        var requestStr = RestApiSerializeHelper.Serialize(transmitOptions, request);
        var responseStr = transmitOptions.Transmit(requestStr, url, timeout, transmitOptions);
        var result = RestApiSerializeHelper.Deserialize<TOutput>(transmitOptions, responseStr, requestStr);
        return result;
    }

    public static async Task<TOutput> SendObjectAsync<TInput, TOutput>(this TInput request, string url, RestApiTransmitAsyncOptions transmitOptions)
        where TInput : class
        where TOutput : class
    {
        var requestStr = RestApiSerializeHelper.Serialize(transmitOptions, request);
        var responseStr = await transmitOptions.TransmitAsync(requestStr, url, transmitOptions);
        var result = RestApiSerializeHelper.Deserialize<TOutput>(transmitOptions, responseStr, requestStr);
        return result;
    }

    public static RestApiTypedResponseWrapper<TOutput> ReceiveAsWrappedTypedResponse<TInput, TOutput>(this TInput request, string url, TimeSpan timeout,
        RestApiTransmitDelegate<TInput, TOutput> transmitMethod, RestApiTransmitOptions transmitOptions)
        where TInput : class
        where TOutput : class
    {
        try
        {
            var result = transmitMethod.Invoke(request, url, timeout, transmitOptions);
            return new RestApiTypedResponseWrapper<TOutput>(result);
        }
        catch (Exception ex)
        {
            return new RestApiTypedResponseWrapper<TOutput>(null, System.Net.HttpStatusCode.OK, false, [ex]);
        }
    }

    public static async Task<RestApiTypedResponseWrapper<TOutput>> ReceiveAsWrappedTypedResponseAsync<TInput, TOutput>(this TInput request, string url,
        RestApiTransmitDelegateAsync<TInput, TOutput> transmitMethod, RestApiTransmitAsyncOptions transmitOptions)
        where TInput : class
        where TOutput : class
    {
        try
        {
            var result = await transmitMethod.Invoke(request, url, transmitOptions);
            return new RestApiTypedResponseWrapper<TOutput>(result);
        }
        catch (Exception ex)
        {
            return new RestApiTypedResponseWrapper<TOutput>(null, System.Net.HttpStatusCode.OK, false, [ex]);
        }
    }

    #endregion Base
}