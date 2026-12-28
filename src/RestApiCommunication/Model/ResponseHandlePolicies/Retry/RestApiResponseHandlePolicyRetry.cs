using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RestApiCommunication.Model.ResponseHandlePolicies.UnauthorizedAccess;
using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Model.ResponseHandlePolicies.Retry;

public sealed class RestApiResponseHandlePolicyRetry(int retryCount, TimeSpan delay) : RestApiBaseResponseHandlePolicy
{
    public Action<bool> CustomActionToRunBeforeRetry { get; set; } = force => { };

    public override RestApiResponseHandleCondition Condition { get; set; } = new RestApiResponseHandleCondition { CustomValidator = (e => true) };

    /// <summary>
    /// A FRESH policy per read — this must never become a cached instance again, because
    /// <see cref="RetryCount"/> below is mutable and counted down per retry. A single static instance
    /// was one retry budget shared by every caller in the process.
    /// </summary>
    public static RestApiResponseHandlePolicyRetry RetryIfEmptyDefaultSettings => new(5, TimeSpan.FromSeconds(5)) { Condition = (new RestApiResponseHandleCondition { CustomValidator = (content => string.IsNullOrEmpty(content)) }) };

    public static RestApiResponseHandlePolicyRetry RetryIfEmpty(int retryCount, TimeSpan delay, List<HttpStatusCode> httpStatusCodes = null, Action<bool> customActionToRunBeforeRetry = null) => new(retryCount, delay) { Condition = (new RestApiResponseHandleCondition { CustomValidator = (content => string.IsNullOrEmpty(content)), StatusCodes = httpStatusCodes ?? [] }), CustomActionToRunBeforeRetry = customActionToRunBeforeRetry };

    public static RestApiResponseHandlePolicyRetry RetryIfCondition(int retryCount, TimeSpan delay, Func<string, bool> customValidator, List<HttpStatusCode> httpStatusCodes = null, Action<bool> customActionToRunBeforeRetry = null) => new(retryCount, delay) { Condition = (new RestApiResponseHandleCondition { CustomValidator = customValidator, StatusCodes = httpStatusCodes ?? [] }), CustomActionToRunBeforeRetry = customActionToRunBeforeRetry };

    private readonly int _retryCountOriginalValue = retryCount;
    public int RetryCount { get; set; } = retryCount;
    public TimeSpan DelayBetweenRequests { get; set; } = delay;

    public override RestApiResponse HandleCondition(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiTransmitOptions restApiTransmitOptions, Func<RestApiTransmitOptions, RestApiResponse> execute)
    {
        var policy = this;
        if (policy.Condition.MeetsCondition(restApiResponse))
        {
            InternalHandleCondition(restApiResponse, restApiRequest, policy, _retryCountOriginalValue);

            Task.Delay(policy.DelayBetweenRequests).RunSync();

            policy.RetryCount--;
            return execute.Invoke(restApiTransmitOptions);
        }
        return restApiResponse;
    }

    public async override Task<RestApiResponse> HandleConditionAsync(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiTransmitAsyncOptions restApiTransmitAsyncOptions, Func<RestApiTransmitAsyncOptions, Task<RestApiResponse>> execute)
    {
        var policy = this;
        if (policy.Condition.MeetsCondition(restApiResponse))
        {
            InternalHandleCondition(restApiResponse, restApiRequest, policy, _retryCountOriginalValue);

            var ct = restApiTransmitAsyncOptions?.CancellationToken ?? CancellationToken.None;
            await Task.Delay(policy.DelayBetweenRequests, ct);

            policy.RetryCount--;
            return await execute.Invoke(restApiTransmitAsyncOptions);
        }
        return restApiResponse;
    }

    internal static void InternalHandleCondition(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiResponseHandlePolicyRetry getTokenAndRetryPolicy, int retryCountOriginalValue)
    {
        if (getTokenAndRetryPolicy.RetryCount <= 0)
        {
            getTokenAndRetryPolicy.RetryCount = retryCountOriginalValue;
            throw new RestApiTransmitFailedUnauthorizedException(restApiResponse.Content);
        }

        getTokenAndRetryPolicy.CustomActionToRunBeforeRetry?.Invoke(true);
    }
}
