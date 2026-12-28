using System.Text.RegularExpressions;
using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Model.ResponseHandlePolicies.UnauthorizedAccess;

public partial class RestApiResponseHandlePolicyUnauthorizedAccessGetTokenAndRetry(int retryCount, TimeSpan delay) : RestApiResponseHandlePolicyUnauthorizedAccess
{
    /// <summary>
    /// A 401 whose body says the caller's IP address is refused ("IP Address is not allowed: …") is a
    /// vendor whitelist problem: a new token cannot fix it, so it throws on the first answer instead of
    /// refreshing the token and retrying the whole budget.
    /// </summary>
    internal static bool IsIpRefusal(string content) => content is not null && IpRefusalRegex().IsMatch(content);

    [GeneratedRegex(@"\bIP(?:\s+address)?(?:\s+\S+)?\s+(?:is\s+)?not\s+(?:allowed|whitelisted|permitted)\b", RegexOptions.IgnoreCase)]
    private static partial Regex IpRefusalRegex();

    private readonly int _retryCountOriginalValue = retryCount;
    public int RetryCount { get; set; } = retryCount;
    public TimeSpan DelayBetweenRequests { get; set; } = delay;

    public override RestApiResponse HandleCondition(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiTransmitOptions restApiTransmitOptions, Func<RestApiTransmitOptions, RestApiResponse> execute)
    {
        var policy = this;

        if ((restApiRequest.Authentication is not null && restApiRequest.Authentication is RestApiCustomNameAccessTokenAuthentication accessTokenAuthentication && accessTokenAuthentication.RetryIfUnauthorizedAccessPolicyDefined))
        {
            if (policy.Condition.MeetsCondition(restApiResponse))
            {
                InternalHandleCondition(restApiResponse, restApiRequest, policy, accessTokenAuthentication, _retryCountOriginalValue);

                Task.Delay(policy.DelayBetweenRequests).RunSync();

                policy.RetryCount--;
                return execute.Invoke(restApiTransmitOptions);
            }
        }
        return restApiResponse;
    }

    public async override Task<RestApiResponse> HandleConditionAsync(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiTransmitAsyncOptions restApiTransmitAsyncOptions, Func<RestApiTransmitAsyncOptions, Task<RestApiResponse>> execute)
    {
        var policy = this;

        if (restApiRequest.Authentication is not null &&
           restApiRequest.Authentication is RestApiCustomNameAccessTokenAuthentication accessTokenAuthentication &&
           accessTokenAuthentication.RetryIfUnauthorizedAccessPolicyDefined)
        {
            if (policy.Condition.MeetsCondition(restApiResponse))
            {
                InternalHandleCondition(restApiResponse, restApiRequest, policy, accessTokenAuthentication, _retryCountOriginalValue);

                var ct = restApiTransmitAsyncOptions?.CancellationToken ?? CancellationToken.None;
                await Task.Delay(policy.DelayBetweenRequests, ct);

                policy.RetryCount--;
                return await execute.Invoke(restApiTransmitAsyncOptions);
            }
        }
        else if (restApiRequest.Authentication is RestApiAsyncBearerAccessTokenAuthentication asyncBearerAuthentication &&
                 asyncBearerAuthentication.RetryIfUnauthorizedAccessPolicyDefined &&
                 policy.Condition.MeetsCondition(restApiResponse))
        {
            if (policy.RetryCount <= 0 || IsIpRefusal(restApiResponse.Content))
            {
                policy.RetryCount = _retryCountOriginalValue;
                throw new RestApiTransmitFailedUnauthorizedException(restApiResponse.Content);
            }

            await asyncBearerAuthentication.RefreshTokenAsync(restApiTransmitAsyncOptions?.CancellationToken ?? CancellationToken.None);
            await Task.Delay(policy.DelayBetweenRequests, restApiTransmitAsyncOptions?.CancellationToken ?? CancellationToken.None);
            policy.RetryCount--;
            return await execute.Invoke(restApiTransmitAsyncOptions);
        }
        return restApiResponse;
    }

    internal static void InternalHandleCondition(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiResponseHandlePolicyUnauthorizedAccessGetTokenAndRetry getTokenAndRetryPolicy, RestApiCustomNameAccessTokenAuthentication accessTokenAuthentication, int retryCountOriginalValue)
    {
        if (getTokenAndRetryPolicy.RetryCount <= 0 || IsIpRefusal(restApiResponse.Content))
        {
            getTokenAndRetryPolicy.RetryCount = retryCountOriginalValue;
            throw new RestApiTransmitFailedUnauthorizedException(restApiResponse.Content);
        }

        accessTokenAuthentication.UpdateTokenDelegate.Invoke(true);

    }
}
