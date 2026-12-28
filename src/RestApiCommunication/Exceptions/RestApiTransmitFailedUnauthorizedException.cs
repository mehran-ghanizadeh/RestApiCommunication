namespace RestApiCommunication.Exceptions;

public class RestApiTransmitFailedUnauthorizedException(string content) : RestApiTransmitFailedException(HttpStatusCode.Unauthorized, content)
{
    public RestApiTransmitFailedUnauthorizedException() : this(null) { }
}
