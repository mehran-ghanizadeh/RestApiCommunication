namespace RestApiCommunication.Exceptions.ExceptionHandlePolicy;

public class RestApiExceptionHandlePolicyIgnoreAndReturnResponse(List<HttpStatusCode> throwExceptionsOnHttpStatusCodes = null) : RestApiExceptionHandlePolicy
{
    private readonly List<HttpStatusCode> _throwExceptionsOnHttpStatusCodes = throwExceptionsOnHttpStatusCodes ?? [];

    public override string HandleException(Exception exception) => throw exception;
    public override string HandleResponse(RestApiResponse response) => 
        _throwExceptionsOnHttpStatusCodes.Contains(response.StatusCode) ? 
            throw new RestApiTransmitFailedException(response.StatusCode, response.Content, response.RequestTarget) :
            response.Content;
}
