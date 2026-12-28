namespace RestApiCommunication.Exceptions;

public class RestApiTransmitFailedRedirectException(string content) : RestApiTransmitFailedException(HttpStatusCode.Redirect, content)
{
    public RestApiTransmitFailedRedirectException() : this(null) { }
}
