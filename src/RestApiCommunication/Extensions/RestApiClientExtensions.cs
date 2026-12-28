using System.Net.Http;
using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Extensions;
public static class RestApiClientExtensions
{
    public static RestApiResponse Head(this RestApiClient client, RestApiRequest request, RestApiTransmitOptions transmitOptions = null) => client.Execute(request, transmitOptions, RestApiMethod.Head);

    public static Task<RestApiResponse> HeadAsync(this RestApiClient client, RestApiRequest request, RestApiTransmitAsyncOptions transmitOptions = null) => client.ExecuteAsync(request, transmitOptions, RestApiMethod.Head);

    public static RestApiResponse Get(this RestApiClient client, RestApiRequest request, RestApiTransmitOptions transmitOptions = null) => client.Execute(request, transmitOptions, RestApiMethod.Get);

    public static Task<RestApiResponse> GetAsync(this RestApiClient client, RestApiRequest request, RestApiTransmitAsyncOptions transmitOptions = null) => client.ExecuteAsync(request, transmitOptions, RestApiMethod.Get);

    public static RestApiResponse Post(this RestApiClient client, RestApiRequest request, RestApiTransmitOptions transmitOptions = null) => client.Execute(request, transmitOptions, RestApiMethod.Post);

    public static Task<RestApiResponse> PostAsync(this RestApiClient client, RestApiRequest request, RestApiTransmitAsyncOptions transmitOptions = null) => client.ExecuteAsync(request, transmitOptions, RestApiMethod.Post);

    public static RestApiResponse Patch(this RestApiClient client, RestApiRequest request, RestApiTransmitOptions transmitOptions = null) => client.Execute(request, transmitOptions, RestApiMethod.Patch);

    public static Task<RestApiResponse> PatchAsync(this RestApiClient client, RestApiRequest request, RestApiTransmitAsyncOptions transmitOptions = null) => client.ExecuteAsync(request, transmitOptions, RestApiMethod.Patch);

    public static RestApiResponse Delete(this RestApiClient client, RestApiRequest request, RestApiTransmitOptions transmitOptions = null) => client.Execute(request, transmitOptions, RestApiMethod.Delete);

    public static Task<RestApiResponse> DeleteAsync(this RestApiClient client, RestApiRequest request, RestApiTransmitAsyncOptions transmitOptions = null) => client.ExecuteAsync(request, transmitOptions, RestApiMethod.Delete);

    public static RestApiResponse Put(this RestApiClient client, RestApiRequest request, RestApiTransmitOptions transmitOptions = null) => client.Execute(request, transmitOptions, RestApiMethod.Put);

    public static Task<RestApiResponse> PutAsync(this RestApiClient client, RestApiRequest request, RestApiTransmitAsyncOptions transmitOptions = null) => client.ExecuteAsync(request, transmitOptions, RestApiMethod.Put);

    public static RestApiResponse Options(this RestApiClient client, RestApiRequest request, RestApiTransmitOptions transmitOptions = null) => client.Execute(request, transmitOptions, RestApiMethod.Options);

    public static Task<RestApiResponse> OptionsAsync(this RestApiClient client, RestApiRequest request, RestApiTransmitAsyncOptions transmitOptions = null) => client.ExecuteAsync(request, transmitOptions, RestApiMethod.Options);

    public static RestApiResponse Copy(this RestApiClient client, RestApiRequest request, RestApiTransmitOptions transmitOptions = null) => client.Execute(request, transmitOptions, RestApiMethod.Copy);

    public static Task<RestApiResponse> CopyAsync(this RestApiClient client, RestApiRequest request, RestApiTransmitAsyncOptions transmitOptions = null) => client.ExecuteAsync(request, transmitOptions, RestApiMethod.Copy);

    public static RestApiResponse Merge(this RestApiClient client, RestApiRequest request, RestApiTransmitOptions transmitOptions = null) => client.Execute(request, transmitOptions, RestApiMethod.Merge);

    public static Task<RestApiResponse> MergeAsync(this RestApiClient client, RestApiRequest request, RestApiTransmitAsyncOptions transmitOptions = null) => client.ExecuteAsync(request, transmitOptions, RestApiMethod.Merge);

    public static RestApiResponse Search(this RestApiClient client, RestApiRequest request, RestApiTransmitOptions transmitOptions = null) => client.Execute(request, transmitOptions, RestApiMethod.Search);

    public static Task<RestApiResponse> SearchAsync(this RestApiClient client, RestApiRequest request, RestApiTransmitAsyncOptions transmitOptions = null) => client.ExecuteAsync(request, transmitOptions, RestApiMethod.Search);

    public static RestApiResponse Trace(this RestApiClient client, RestApiRequest request, RestApiTransmitOptions transmitOptions = null) => client.Execute(request, transmitOptions, RestApiMethod.Trace);

    public static Task<RestApiResponse> TraceAsync(this RestApiClient client, RestApiRequest request, RestApiTransmitAsyncOptions transmitOptions = null) => client.ExecuteAsync(request, transmitOptions, RestApiMethod.Trace);

}
