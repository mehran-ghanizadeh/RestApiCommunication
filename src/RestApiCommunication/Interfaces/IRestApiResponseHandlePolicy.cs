using RestApiCommunication.Model.ResponseHandlePolicies;
using RestApiCommunication.Model.TransmitOptions;

#nullable enable

namespace RestApiCommunication.Interfaces;

public interface IRestApiResponseHandlePolicy
{
    RestApiResponseHandleCondition Condition { get; set; }

    RestApiResponse HandleCondition(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiTransmitOptions? restApiTransmitOptions, Func<RestApiTransmitOptions?, RestApiResponse> execute);
    Task<RestApiResponse> HandleConditionAsync(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiTransmitAsyncOptions? restApiTransmitAsyncOptions, Func<RestApiTransmitAsyncOptions?, Task<RestApiResponse>> execute);
}