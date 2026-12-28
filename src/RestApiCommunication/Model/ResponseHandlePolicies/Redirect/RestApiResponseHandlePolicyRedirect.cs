using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Model.ResponseHandlePolicies.Redirect;

public abstract class RestApiResponseHandlePolicyRedirect : RestApiBaseResponseHandlePolicy
{
    public override RestApiResponseHandleCondition Condition { get; set; } = new() { StatusCodes = [HttpStatusCode.Redirect, HttpStatusCode.TemporaryRedirect] };

    // These two carry no per-request state, so one shared instance is correct.
    public static RestApiResponseHandlePolicyRedirect IgnoreAndReturnResponse { get; private set; } = new RestApiResponseHandlePolicyRedirectIgnoreAndReturnResponse();
    public static RestApiResponseHandlePolicyRedirect ThrowException { get; private set; } = new RestApiResponseHandlePolicyRedirectThrowException();

    /// <summary>
    /// A FRESH policy per read — this must never become a cached instance again.
    /// <para>
    /// <c>RestApiResponseHandlePolicyRedirectApplyRedirection</c> counts down a mutable
    /// <c>RetryCount</c>, and <c>RestApiBaseTransmitOptions</c> seeds this into the policy list of
    /// EVERY transmit-options object. As a single static it was therefore one redirect budget shared
    /// by every remote service in the process, decremented non-atomically and never restored on success —
    /// so the fourth redirect anywhere threw <c>RestApiTransmitFailedUnauthorizedException</c> from a
    /// request that had done nothing wrong.
    /// </para>
    /// </summary>
    public static RestApiResponseHandlePolicyRedirect ApplyRedirectionDefaultSettings => new RestApiResponseHandlePolicyRedirectApplyRedirection(3);
    public static RestApiResponseHandlePolicyRedirect ApplyRedirection(int retryCount) => new RestApiResponseHandlePolicyRedirectApplyRedirection(retryCount);
}
