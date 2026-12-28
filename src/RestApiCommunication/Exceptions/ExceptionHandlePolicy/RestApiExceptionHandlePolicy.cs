using RestApiCommunication.Exceptions.ExceptionHandlePolicy;

namespace RestApiCommunication.Exceptions.ExceptionHandlePolicy;

public abstract class RestApiExceptionHandlePolicy
{
    public abstract string HandleException(Exception exception);
    public abstract string HandleResponse(RestApiResponse response);

    public static RestApiExceptionHandlePolicy IgnoreAndReturnResponse { get; private set; } = new RestApiExceptionHandlePolicyIgnoreAndReturnResponse();
    public static RestApiExceptionHandlePolicy ReturnNull { get; private set; } = new RestApiExceptionHandlePolicyReturnNull();
    public static RestApiExceptionHandlePolicy ThrowException { get; private set; } = new RestApiExceptionHandlePolicyThrowException();
}
