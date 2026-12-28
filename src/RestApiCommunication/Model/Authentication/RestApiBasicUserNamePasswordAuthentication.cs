namespace RestApiCommunication.Model.Authentication;
public class RestApiBasicUserNamePasswordAuthentication(string userName, string password) 
    : RestApiCustomNameUserNamePasswordAuthentication(userName, password, "Basic") { }