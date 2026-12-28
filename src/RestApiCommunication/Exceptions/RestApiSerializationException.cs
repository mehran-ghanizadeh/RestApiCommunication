using System;
namespace RestApiCommunication.Exceptions;
public class RestApiSerializationException<T>(Exception innerException) : RestApiException($"{typeof(RestApiSerializationException<T>).Name}:: error on serialization to type <{typeof(T)}>", innerException) { }