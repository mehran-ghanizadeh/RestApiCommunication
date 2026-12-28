using RestApiCommunication.Model.Delegates;

namespace RestApiCommunication.Model.Authentication;

public class RestApiBasicAccessTokenAuthentication : RestApiCustomNameAccessTokenAuthentication
{
    private const string customName = "Basic";

    public RestApiBasicAccessTokenAuthentication(RestApiAccessTokenDelegate updateTokenDelegate)
        : base(updateTokenDelegate, customName) { }

    public RestApiBasicAccessTokenAuthentication(string accessToken)
        : base(accessToken, customName) { }
}
