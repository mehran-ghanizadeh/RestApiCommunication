namespace RestApiCommunication.Exceptions.ExceptionHandlePolicy;

public class RestApiExceptionHandlePolicyReturnNull : RestApiExceptionHandlePolicy
{
    public override string HandleException(Exception exception) => null;
    public override string HandleResponse(RestApiResponse response) => null;
}
