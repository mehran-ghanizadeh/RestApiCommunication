using System.Net;
using System.Threading.Tasks;
using RestApiCommunication.Exceptions;
using RestApiCommunication.Model;
using RestApiCommunication.Model.Authentication;
using RestApiCommunication.Model.ResponseHandlePolicies.UnauthorizedAccess;
using RestApiCommunication.Model.TransmitOptions;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// A 401 that refuses the caller's IP address cannot be fixed by a new token, so the get-token-and-retry
/// policy throws on the first answer instead of refreshing and retrying its whole budget.
/// </summary>
public class UnauthorizedIpRefusalTests
{
    [Theory]
    [InlineData("IP Address is not allowed: 167.235.208.180", true)]
    [InlineData("{\"message\":\"Access from this IP address is not allowed.\"}", true)]
    [InlineData("IP 1.2.3.4 is not whitelisted", true)]
    [InlineData("Token expired", false)]
    [InlineData("{\"ip\":\"1.2.3.4\",\"message\":\"Unauthorized\"}", false)]
    [InlineData(null, false)]
    public void Recognises_an_ip_refusal_body(string content, bool expected) =>
        Assert.Equal(expected, RestApiResponseHandlePolicyUnauthorizedAccessGetTokenAndRetry.IsIpRefusal(content));

    [Fact]
    public async Task An_ip_refusal_throws_without_refreshing_the_token_or_retrying()
    {
        var (policy, request, tokenRefreshes) = Arrange();
        var retries = 0;

        await Assert.ThrowsAsync<RestApiTransmitFailedUnauthorizedException>(() => policy.HandleConditionAsync(
            Unauthorized("IP Address is not allowed: 167.235.208.180"), request, null,
            _ => { retries++; return Task.FromResult(new RestApiResponse()); }));

        Assert.Equal(0, tokenRefreshes());
        Assert.Equal(0, retries);
    }

    [Fact]
    public async Task Any_other_401_still_refreshes_the_token_and_retries()
    {
        var (policy, request, tokenRefreshes) = Arrange();
        var retries = 0;

        await policy.HandleConditionAsync(
            Unauthorized("Token expired"), request, null,
            _ => { retries++; return Task.FromResult(new RestApiResponse { StatusCode = HttpStatusCode.OK }); });

        Assert.Equal(1, tokenRefreshes());
        Assert.Equal(1, retries);
    }

    private static (RestApiResponseHandlePolicyUnauthorizedAccessGetTokenAndRetry, RestApiRequest, System.Func<int>) Arrange()
    {
        var refreshes = 0;
        var auth = new RestApiCustomNameAccessTokenAuthentication(force => { if (force) refreshes++; return new() { Token = "t" }; })
        {
            RetryIfUnauthorizedAccessPolicyDefined = true,
        };
        return (new(5, System.TimeSpan.Zero), new RestApiRequest { Authentication = auth }, () => refreshes);
    }

    private static RestApiResponse Unauthorized(string content) => new() { StatusCode = HttpStatusCode.Unauthorized, Content = content };
}
