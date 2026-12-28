using RestApiCommunication.Model;
using RestApiCommunication.Exceptions.ExceptionHandlePolicy;
using RestApiCommunication.Model.ResponseHandlePolicies;

namespace RestApiCommunication.Interfaces;

public interface IRestApiTransmitOptions
{
    RestApiSerializerType Serializer { get; set; }
    RestApiSerializerType Deserializer { get; set; }
    RestApiContentType RequestContentType { get; set; }
    RestApiContentType ResponseContentType { get; set; }
    RestApiExceptionHandlePolicy ExceptionHandlePolicy { get; set; }
    RestApiSoapOptions SoapOptions { get; set; }
    RestApiAuthentication Authentication { get; set; }
    RestApiHeaderCollection AdditionalRequestHeaders { get; set; }
    bool ThrowErrorOnSerializationError { get; set; }
    bool ThrowErrorOnDeserializationError { get; set; }
    bool ThrowErrorOnEmptyResponse { get; set; }
    bool UnescapeCharactersInLog { get; set; }
    bool LogResponseBodyOnlyOnFailure { get; set; }
    SslProtocols SslProtocolType { get; set; }
    HttpCompletionOption CompletionOption { get; set; }

    Action CustomActionBeforeSerialization { get; set; }
    Action<RestApiRequest> CustomActionAfterSerialization { get; set; }
    Action<RestApiResponse> CustomActionBeforeDeserialization { get; set; }
    Action CustomActionAfterDeserialization { get; set; }

    Action<string> CustomValidatorBeforeDeserialization { get; set; }
    Action<string> CustomValidatorAfterSerialization { get; set; }

    Func<string, HttpStatusCode, HttpStatusCode> ReportedStatusResolver { get; set; }

    TimeSpan? Timeout { get; }
    CancellationToken CancellationToken { get; }
    bool IsTokenExplicit { get; }
    CancellationContext CancellationContext { get; set; }
    List<RestApiBaseResponseHandlePolicy> ResponseHandlePolicyList { get; set; }

    IRestApiTransmitOptions Clone(RestApiSerializerType serializerType);
    IRestApiTransmitOptions Clone(RestApiContentType contentType);
    IRestApiTransmitOptions Clone(RestApiSerializerType serializerType, RestApiContentType contentType);
    IRestApiTransmitOptions Clone();
}
