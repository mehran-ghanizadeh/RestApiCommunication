using RestApiCommunication.Exceptions.ExceptionHandlePolicy;

namespace RestApiCommunication.Serializing;
public static partial class RestApiSerializeHelper
{
    public static string Serialize<T>(IRestApiTransmitOptions transmitOptions, T obj)         where T : class
        => SerializeInternal(transmitOptions.Serializer switch
        {
            RestApiSerializerType.None => DummySerializer.Serialize,
            RestApiSerializerType.Xml => XmlCustomSerializer.Serialize,
            RestApiSerializerType.Json => JsonCustomSerializer.Serialize,
            RestApiSerializerType.Custom => BasicCustomSerializer.Serialize,
            RestApiSerializerType.GraphQL => GraphQLCustomSerializer.Serialize,
            RestApiSerializerType.QueryString => QueryStringCustomSerializer.Serialize,
            RestApiSerializerType.SoapEnvelope => SoapEnvelopeCustomSerializer.Serialize,
            RestApiSerializerType.FormUrlEncoded => FormUrlEncodedCustomSerializer.Serialize,
            RestApiSerializerType.JsonArrayUsingRegex => JsonCustomSerializer.Serialize,
            RestApiSerializerType.JsonArrayUsingStream => JsonCustomSerializer.Serialize,
            _ => JsonCustomSerializer.Serialize,
        },
            obj, transmitOptions);

    public static T Deserialize<T>(IRestApiTransmitOptions transmitOptions, string serialized, string request = null)          where T : class
        => DeserializeInternal<T>(transmitOptions.Deserializer switch
        {
            RestApiSerializerType.None => DummySerializer.Deserialize<T>,
            RestApiSerializerType.Xml => XmlCustomSerializer.Deserialize<T>,
            RestApiSerializerType.Json => JsonCustomSerializer.Deserialize<T>,
            RestApiSerializerType.Custom => throw new NotSupportedException(SendOnlyMessage(nameof(RestApiSerializerType.Custom))),
            RestApiSerializerType.GraphQL => GraphQLCustomSerializer.Deserialize<T>,
            RestApiSerializerType.QueryString => throw new NotSupportedException(SendOnlyMessage(nameof(RestApiSerializerType.QueryString))),
            RestApiSerializerType.SoapEnvelope => SoapEnvelopeCustomSerializer.Deserialize<T>,
            RestApiSerializerType.FormUrlEncoded => throw new NotSupportedException(SendOnlyMessage(nameof(RestApiSerializerType.FormUrlEncoded))),
            RestApiSerializerType.JsonArrayUsingRegex => JsonCustomSerializer.DeserializeArrayUsingRegex<T>,
            RestApiSerializerType.JsonArrayUsingStream => JsonCustomSerializer.DeserializeArrayUsingStream<T>,
            _ => JsonCustomSerializer.Deserialize<T>
        },
            serialized, request, transmitOptions);

    private static string SerializeInternal<T>(Func<T, IRestApiTransmitOptions, string> serializer, T obj, IRestApiTransmitOptions transmitOptions)
        where T : class
    {
        transmitOptions.CustomActionBeforeSerialization?.Invoke();

        try
        {
            return serializer.Invoke(obj, transmitOptions);
        }
        catch (Exception ex)
        {
            // The REQUEST flag, not ThrowErrorOnDeserializationError: that one governs reading the
            // response, and borrowing it here meant a caller that tolerates an unreadable ack also had
            // its request-encoding failures swallowed — the null then went out as an empty POST body.
            return transmitOptions.ThrowErrorOnSerializationError ?
                throw new RestApiSerializationException<T>(ex) :
                default;
        }
    }

    private static string SendOnlyMessage(string format) =>
        $"RestApiSerializerType.{format} is a send-only serializer (request encoding); deserialization is not supported. " +
        "Set transmitOptions.Deserializer to a response format (Json, Xml, GraphQL, or SoapEnvelope).";

    private static T DeserializeInternal<T>(Func<string, IRestApiTransmitOptions, T> deserializer, string serialized, string request, IRestApiTransmitOptions transmitOptions)
        where T : class
    {
        try
        {
            if (string.IsNullOrEmpty(serialized))
                return default; //empty response error handled before

            return deserializer.Invoke(serialized, transmitOptions);
        }
        catch (RestApiUnparseableBodyException ex)
        {
            // Recorded whatever we go on to answer: an operation that does not want the exception may
            // still want to know, and a policy that only recorded what it also threw could never be
            // rolled out by observation first.
            RestApiTransmissionScope.MarkUnparseableResponse();

            // One way in and one way out. The operation scope the base client layer opens around
            // Book/OrderTicket asks for the raise; an explicit ThrowErrorOnDeserializationError = false
            // refuses it, because a caller that has said "never throw here" (some cache and peer-service clients --
            // neither on a money path) made a decision, not an oversight.
            // Default is default: nothing changes for a caller that asked for nothing.
            //
            // There is deliberately no per-call flag beside this. An unparseable body IS a
            // deserialization error -- the LooksLikeJson short-circuit is why it never reached
            // ThrowErrorOnDeserializationError -- so a second option on the transmit options would have
            // been a second name for one concept, and it had no call site to justify it.
            var raise = transmitOptions.ThrowErrorOnDeserializationError
                        && RestApiTransmissionScope.UnparseableResponseIsTransportFailure;

            if (!raise)
                return default;

            // The same wrapper a real parse failure gets, on purpose: RestApiDeserializationException<T>
            // is already absent from the base client layer.IsNeverTransmittedFailure, which is exactly right
            // here -- a body came back, so the request was transmitted and the outcome is ambiguous
            // rather than safe. Nothing in the base client layer needs a new arm to handle this.
            throw new RestApiDeserializationException<T>(serialized, ex);
        }
        catch (Exception ex)
        {
            if (transmitOptions.ThrowErrorOnDeserializationError)
            {
                if (transmitOptions.Deserializer != RestApiSerializerType.SoapEnvelope &&
                    transmitOptions.Deserializer != RestApiSerializerType.Xml)
                    throw new RestApiDeserializationException<T>(serialized, ex);

                throw RestApiSoapFaultException.RaiseAppropriateException(serialized, new RestApiDeserializationException<T>(serialized, ex), ex);
            }
            else
            {
                return default;
            }
        }
        finally
        {
            transmitOptions.CustomActionAfterDeserialization?.Invoke();
        }
    }
}