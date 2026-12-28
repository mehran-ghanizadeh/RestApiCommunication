namespace RestApiCommunication.Exceptions.ExceptionHandlePolicy;

public class RestApiExceptionHandlePolicyThrowException : RestApiExceptionHandlePolicy
{
    public override string HandleException(Exception exception) => throw exception;
    public override string HandleResponse(RestApiResponse response) 
        => throw RestApiSoapFaultException.RaiseAppropriateException(response.Content, new RestApiTransmitFailedException(response.StatusCode, response.Content, response.RequestTarget));
}