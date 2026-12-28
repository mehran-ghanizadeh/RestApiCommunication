using RestApiCommunication.Model.TransmitOptions;
using RestApiCommunication.Extensions;

#nullable enable

namespace RestApiCommunication.Model.ResponseHandlePolicies.Redirect;

public class RestApiResponseHandlePolicyRedirectApplyRedirection(int retryCount) : RestApiResponseHandlePolicyRedirect
{
    private readonly int _retryCountOriginalValue = retryCount;
    public int RetryCount { get; set; } = retryCount;
    public TimeSpan DelayBetweenRequests { get; } = TimeSpan.FromSeconds(1);

    public override RestApiResponse HandleCondition(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiTransmitOptions? restApiTransmitOptions, Func<RestApiTransmitOptions?, RestApiResponse> execute)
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

    public async override Task<RestApiResponse> HandleConditionAsync(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiTransmitAsyncOptions? restApiTransmitAsyncOptions, Func<RestApiTransmitAsyncOptions?, Task<RestApiResponse>> execute)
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

    internal static void InternalHandleCondition(RestApiResponse restApiResponse, RestApiRequest restApiRequest, RestApiResponseHandlePolicyRedirectApplyRedirection policy, int retryCountOriginalValue)
    {
        // OrdinalIgnoreCase: header names are ASCII tokens with no linguistic content, and the
        // invariant-culture form both costs an ICU comparison per header and lets ignorable characters
        // decide whether a Location header is recognised.
        var url = restApiResponse.Headers.FirstOrDefault(q => q.Name.Equals("location", StringComparison.OrdinalIgnoreCase))?.Value;
        if (url is null)
            return;

        var setCookie = RestApiCookie.Parse(restApiResponse.Headers.FirstOrDefault(q => q.Name.Equals("set-cookie", StringComparison.OrdinalIgnoreCase))?.Value);

        var (baseUrl, queryString) = url.SplitUrlParts();

        restApiRequest.Url = baseUrl;

        if (!string.IsNullOrEmpty(queryString) &&
            (restApiRequest.Method.Equals(HttpMethod.Get) ||
            restApiRequest.Method.Equals(HttpMethod.Delete) ||
            restApiRequest.Method.Equals(HttpMethod.Head)))
            restApiRequest.Content = queryString;


        if (setCookie is not null)
            restApiRequest.Cookies.Add(new RestApiCookie(setCookie.Name, setCookie.Value));

        if (policy.RetryCount <= 0)
        {
            policy.RetryCount = retryCountOriginalValue;
            throw new RestApiTransmitFailedUnauthorizedException(restApiResponse.Content);
        }
    }
}
