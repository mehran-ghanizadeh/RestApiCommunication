using System.Security.AccessControl;
using RestApiCommunication.Model.Delegates;

namespace RestApiCommunication.Model.Authentication;
public class RestApiBearerAccessTokenAuthentication : RestApiCustomNameAccessTokenAuthentication
{
    private const string customName = "Bearer";

    public RestApiBearerAccessTokenAuthentication(RestApiAccessTokenDelegate updateTokenDelegate)
        : base(updateTokenDelegate, customName) { }

    public RestApiBearerAccessTokenAuthentication(string accessToken)
        : base(accessToken, customName) { }
}