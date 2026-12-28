using RestApiCommunication.Model.Delegates;

namespace RestApiCommunication.Model.Authentication;
public class RestApiCustomNameAccessTokenAuthentication
    : RestApiAuthentication
{
    public RestApiCustomNameAccessTokenAuthentication(string accessToken, string customName)
    {
        UpdateTokenDelegate = (_) => new() { Token = accessToken };
        CustomName = customName;
    }
    public RestApiCustomNameAccessTokenAuthentication(RestApiAccessTokenDelegate updateTokenDelegate, string customName)
    {
        UpdateTokenDelegate = updateTokenDelegate;
        CustomName = customName;
    }

    public RestApiCustomNameAccessTokenAuthentication(string accessToken) : this(accessToken, null) { }
    public RestApiCustomNameAccessTokenAuthentication(RestApiAccessTokenDelegate updateTokenDelegate) : this(updateTokenDelegate, null) { }

    public virtual bool RetryIfUnauthorizedAccessPolicyDefined { get; set; }
    public virtual RestApiAccessTokenDelegate UpdateTokenDelegate { get; set; }

    public string CustomName { get; private set; }

    public override RestApiHeaderCollection ToRestApiHeaderCollection()
    {
        var prefix = string.IsNullOrEmpty(CustomName) ? null : $"{CustomName} ";
        var result = UpdateTokenDelegate.Invoke(false);

        return [ new RestApiHeader("Authorization", $"{prefix}{result?.Token}")];
    }
    public override void Invoke() => UpdateTokenDelegate.Invoke(false);
}