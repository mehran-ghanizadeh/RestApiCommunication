namespace RestApiCommunication.Model.Authentication;
public class RestApiCustomNameUserNamePasswordAuthentication(string userName, string password, string customName) 
    : RestApiAuthentication
{
    public string UserName => userName;
    public string Password => password;
    public string CustomName => customName;

    public override RestApiHeaderCollection ToRestApiHeaderCollection() => [new RestApiHeader("Authorization", (string.IsNullOrEmpty(customName) ? null : $"{customName} ") + $"{Convert.ToBase64String(Encoding.Default.GetBytes($"{userName}:{password}"))}") ];
}