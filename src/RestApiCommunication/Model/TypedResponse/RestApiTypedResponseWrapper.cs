namespace RestApiCommunication.Model.TypedResponse;
public class RestApiTypedResponseWrapper<T>
{
    public RestApiTypedResponseWrapper(T response)
    {
        Response = response;
    }

    public RestApiTypedResponseWrapper(T response, HttpStatusCode statusCode)
    {
        Response = response;
        StatusCode = statusCode;
        Success = statusCode == HttpStatusCode.OK ||
            statusCode == HttpStatusCode.Accepted ||
            statusCode == HttpStatusCode.Continue;
    }

    public RestApiTypedResponseWrapper(T response, HttpStatusCode statusCode, bool success, List<Exception> exceptions = null, List<string> errors = null)
    {
        Response = response;
        StatusCode = statusCode;
        Success = success;

        Exceptions = exceptions ?? [];
        Errors = errors ?? [];
    }

    public HttpStatusCode StatusCode { get; private set; } = HttpStatusCode.OK;
    public bool Success { get; private set; } = true;
    public List<string> Errors { get; private set; } = [];
    public bool HasErrors => Errors.Any();
    public List<Exception> Exceptions { get; private set; } = [];
    public bool HasExceptions => Exceptions.Any();
    public T Response { get; private set; }
}