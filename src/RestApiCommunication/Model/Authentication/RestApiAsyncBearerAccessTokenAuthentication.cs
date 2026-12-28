using RestApiCommunication.Model.Delegates;

namespace RestApiCommunication.Model.Authentication;

public class RestApiAsyncBearerAccessTokenAuthentication(RestApiAsyncAccessTokenDelegate updateTokenAsyncDelegate)
    : RestApiAuthentication
{
    public bool RetryIfUnauthorizedAccessPolicyDefined { get; set; }

    public override RestApiHeaderCollection ToRestApiHeaderCollection()
        => throw new InvalidOperationException("Asynchronous bearer-token authentication requires an asynchronous REST transmit method.");

    public async override Task<RestApiHeaderCollection> ToRestApiHeaderCollectionAsync(CancellationToken cancellationToken = default)
    {
        var result = await updateTokenAsyncDelegate(false, cancellationToken);
        return [new RestApiHeader("Authorization", $"Bearer {result?.Token}")];
    }

    public async Task RefreshTokenAsync(CancellationToken cancellationToken)
        => await updateTokenAsyncDelegate(true, cancellationToken);
}
