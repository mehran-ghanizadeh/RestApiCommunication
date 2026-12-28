namespace RestApiCommunication.Model.Authentication;

public class RestApiBearerUserNamePasswordAuthentication(string userName, string password)
    : RestApiCustomNameUserNamePasswordAuthentication(userName, password, "Bearer")
{ }