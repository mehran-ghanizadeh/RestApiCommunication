using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Model.ResponseHandlePolicies.UnauthorizedAccess;

public abstract class RestApiResponseHandlePolicyUnauthorizedAccess : RestApiBaseResponseHandlePolicy
{
    public override RestApiResponseHandleCondition Condition { get; set; } = new RestApiResponseHandleCondition { StatusCodes = [HttpStatusCode.Unauthorized] };

    // These two carry no per-request state, so one shared instance is correct.
    public static RestApiResponseHandlePolicyUnauthorizedAccess IgnoreAndReturnResponse { get; private set; } = new RestApiResponseHandlePolicyUnauthorizedAccessIgnoreAndReturnResponse();
    public static RestApiResponseHandlePolicyUnauthorizedAccess ThrowException { get; private set; } = new RestApiResponseHandlePolicyUnauthorizedAccessThrowException();

    /// <summary>
    /// A FRESH policy per read — this must never become a cached instance again.
    /// <para>
    /// <c>RestApiResponseHandlePolicyUnauthorizedAccessGetTokenAndRetry</c> counts down a mutable
    /// <c>RetryCount</c>, and <c>RestApiBaseTransmitOptions</c> seeds this into the policy list of
    /// EVERY transmit-options object. As a single static it was therefore one 401-retry budget shared
    /// by every remote service in the process, decremented non-atomically and never restored on success.
    /// </para>
    /// </summary>
    public static RestApiResponseHandlePolicyUnauthorizedAccess GetTokenAndRetryDefaultSettings => new RestApiResponseHandlePolicyUnauthorizedAccessGetTokenAndRetry(5, TimeSpan.FromSeconds(5));
    public static RestApiResponseHandlePolicyUnauthorizedAccess GetTokenAndRetry(int retryCount, TimeSpan delay) => new RestApiResponseHandlePolicyUnauthorizedAccessGetTokenAndRetry(retryCount, delay);
}
