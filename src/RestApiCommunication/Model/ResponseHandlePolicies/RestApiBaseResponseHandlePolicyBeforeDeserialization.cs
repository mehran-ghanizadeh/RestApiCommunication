using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RestApiCommunication.Model.ResponseHandlePolicies.Redirect;
using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Model.ResponseHandlePolicies;

public abstract class RestApiBaseResponseHandlePolicy : IRestApiResponseHandlePolicy
{
    public virtual int Order { get; set; }
    public virtual RestApiResponseHandleCondition Condition { get; set; } = new();

    public virtual RestApiResponse HandleCondition(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiTransmitOptions restApiTransmitOptions, Func<RestApiTransmitOptions, RestApiResponse> execute) 
        => restApiResponse;

    public virtual Task<RestApiResponse> HandleConditionAsync(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiTransmitAsyncOptions restApiTransmitAsyncOptions, Func<RestApiTransmitAsyncOptions, Task<RestApiResponse>> execute) 
        => Task.FromResult(restApiResponse);
}