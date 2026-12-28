using System.Linq;
using RestApiCommunication.Interfaces;
using RestApiCommunication.Model.ResponseHandlePolicies.Redirect;
using RestApiCommunication.Model.ResponseHandlePolicies.Retry;
using RestApiCommunication.Model.ResponseHandlePolicies.UnauthorizedAccess;
using RestApiCommunication.Model.TransmitOptions;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Pins the rule that a policy that counts
/// down a retry budget may never be a shared static, and a policy that counts nothing still may be.
/// </summary>
public class ResponseHandlePolicyStateTests
{
    [Fact]
    public void Retry_counting_defaults_hand_out_a_fresh_policy_per_read()
    {
        Assert.NotSame(
            RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings,
            RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings);

        Assert.NotSame(
            RestApiResponseHandlePolicyUnauthorizedAccess.GetTokenAndRetryDefaultSettings,
            RestApiResponseHandlePolicyUnauthorizedAccess.GetTokenAndRetryDefaultSettings);

        Assert.NotSame(
            RestApiResponseHandlePolicyRetry.RetryIfEmptyDefaultSettings,
            RestApiResponseHandlePolicyRetry.RetryIfEmptyDefaultSettings);
    }

    [Fact]
    public void Stateless_defaults_are_still_shared()
    {
        // These carry no counter, so one instance per process remains correct — and this test is what
        // stops a future sweep from "consistently" turning them into per-read allocations too.
        Assert.Same(
            RestApiResponseHandlePolicyRedirect.ThrowException,
            RestApiResponseHandlePolicyRedirect.ThrowException);

        Assert.Same(
            RestApiResponseHandlePolicyRedirect.IgnoreAndReturnResponse,
            RestApiResponseHandlePolicyRedirect.IgnoreAndReturnResponse);

        Assert.Same(
            RestApiResponseHandlePolicyUnauthorizedAccess.ThrowException,
            RestApiResponseHandlePolicyUnauthorizedAccess.ThrowException);

        Assert.Same(
            RestApiResponseHandlePolicyUnauthorizedAccess.IgnoreAndReturnResponse,
            RestApiResponseHandlePolicyUnauthorizedAccess.IgnoreAndReturnResponse);
    }

    [Fact]
    public void Exhausting_one_policys_budget_leaves_the_next_one_full()
    {
        var first = (RestApiResponseHandlePolicyRedirectApplyRedirection)
            RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings;
        var second = (RestApiResponseHandlePolicyRedirectApplyRedirection)
            RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings;

        Assert.Equal(3, first.RetryCount);

        // Stand in for a request that followed three redirects.
        first.RetryCount = 0;

        Assert.Equal(3, second.RetryCount);
    }

    [Fact]
    public void Two_transmit_options_do_not_share_a_redirect_budget()
    {
        // The real shape of the bug: RestApiBaseTransmitOptions seeds this list for EVERY request, so
        // when the seeded policies were statics, one request's redirects drained every other request's
        // budget process-wide — and the fourth redirect anywhere threw
        // RestApiTransmitFailedUnauthorizedException from a request that had done nothing wrong.
        var a = RedirectPolicyOf(new RestApiTransmitOptions(null));
        var b = RedirectPolicyOf(new RestApiTransmitOptions(null));

        Assert.NotSame(a, b);

        a.RetryCount--;
        a.RetryCount--;
        a.RetryCount--;

        Assert.Equal(0, a.RetryCount);
        Assert.Equal(3, b.RetryCount);
    }

    [Fact]
    public void Two_transmit_options_do_not_share_an_unauthorized_retry_budget()
    {
        var a = UnauthorizedPolicyOf(new RestApiTransmitOptions(null));
        var b = UnauthorizedPolicyOf(new RestApiTransmitOptions(null));

        Assert.NotSame(a, b);

        a.RetryCount = 0;

        Assert.Equal(5, b.RetryCount);
    }

    [Fact]
    public void A_clone_keeps_the_originals_budget()
    {
        // The counterpart guarantee: within ONE logical request the retry recursion must keep counting
        // down the same instance, or the bound on the recursion disappears. CopyProperties passes the
        // list by reference for exactly this reason.
        var options = new RestApiTransmitOptions(null);
        var clone = options.Clone();

        Assert.Same(RedirectPolicyOf(options), RedirectPolicyOf(clone));
    }

    private static RestApiResponseHandlePolicyRedirectApplyRedirection RedirectPolicyOf(IRestApiTransmitOptions options) =>
        options.ResponseHandlePolicyList.OfType<RestApiResponseHandlePolicyRedirectApplyRedirection>().Single();

    private static RestApiResponseHandlePolicyUnauthorizedAccessGetTokenAndRetry UnauthorizedPolicyOf(IRestApiTransmitOptions options) =>
        options.ResponseHandlePolicyList.OfType<RestApiResponseHandlePolicyUnauthorizedAccessGetTokenAndRetry>().Single();
}
