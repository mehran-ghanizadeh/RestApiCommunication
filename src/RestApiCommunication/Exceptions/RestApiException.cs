using System;
namespace RestApiCommunication.Exceptions;
public class RestApiException : Exception
{
    public RestApiException() : base($"{typeof(RestApiException).Name}::") { }

    public RestApiException(Exception innerException = null) : base($"{typeof(RestApiException).Name}::", innerException) { }

    public RestApiException(string message) : base($"{typeof(RestApiException).Name}:: {message}") { }

    public RestApiException(string message, Exception innerException) : base($"{typeof(RestApiException).Name}:: {message}", innerException) { }
};