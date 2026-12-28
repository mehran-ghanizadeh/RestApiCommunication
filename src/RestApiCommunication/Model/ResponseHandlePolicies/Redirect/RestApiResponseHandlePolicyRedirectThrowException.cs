using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Model.ResponseHandlePolicies.Redirect;

public class RestApiResponseHandlePolicyRedirectThrowException : RestApiResponseHandlePolicyRedirect
{
    public override RestApiResponse HandleCondition(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiTransmitOptions restApiTransmitOptions, Func<RestApiTransmitOptions, RestApiResponse> execute) 
        => throw new RestApiTransmitFailedRedirectException(restApiResponse.Content);

    public override Task<RestApiResponse> HandleConditionAsync(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiTransmitAsyncOptions restApiTransmitAsyncOptions, Func<RestApiTransmitAsyncOptions, Task<RestApiResponse>> execute) 
        => throw new RestApiTransmitFailedUnauthorizedException(restApiResponse.Content);
}
