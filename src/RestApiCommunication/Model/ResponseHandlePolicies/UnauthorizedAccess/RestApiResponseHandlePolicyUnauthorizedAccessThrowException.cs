using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Model.ResponseHandlePolicies.UnauthorizedAccess;

public class RestApiResponseHandlePolicyUnauthorizedAccessThrowException : RestApiResponseHandlePolicyUnauthorizedAccess
{
    public override RestApiResponse HandleCondition(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiTransmitOptions restApiTransmitOptions, Func<RestApiTransmitOptions, RestApiResponse> execute) 
        => throw new RestApiTransmitFailedUnauthorizedException(restApiResponse.Content);

    public override Task<RestApiResponse> HandleConditionAsync(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiTransmitAsyncOptions restApiTransmitAsyncOptions, Func<RestApiTransmitAsyncOptions, Task<RestApiResponse>> execute) 
        => throw new RestApiTransmitFailedUnauthorizedException(restApiResponse.Content);
}
