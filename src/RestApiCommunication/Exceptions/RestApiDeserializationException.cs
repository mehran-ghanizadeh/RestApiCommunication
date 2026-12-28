using System;
namespace RestApiCommunication.Exceptions;
public class RestApiDeserializationException<T>(string content, Exception innerException = null) : RestApiException($"{typeof(RestApiDeserializationException<T>).Name}:: error on deserialization to type <{typeof(T)}> :: {content}", innerException)
{
    public string Content => content;
}