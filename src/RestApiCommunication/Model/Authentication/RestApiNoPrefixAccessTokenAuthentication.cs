using RestApiCommunication.Model.Delegates;

namespace RestApiCommunication.Model.Authentication;

public class RestApiNoPrefixAccessTokenAuthentication : RestApiCustomNameAccessTokenAuthentication
{
    public RestApiNoPrefixAccessTokenAuthentication(RestApiAccessTokenDelegate updateTokenDelegate)
        : base(updateTokenDelegate, string.Empty) { }

    public RestApiNoPrefixAccessTokenAuthentication(string accessToken)
        : base(accessToken, string.Empty) { }
}