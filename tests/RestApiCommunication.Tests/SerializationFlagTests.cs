using System;
using Newtonsoft.Json;
using RestApiCommunication.Enums;
using RestApiCommunication.Exceptions;
using RestApiCommunication.Model.TransmitOptions;
using RestApiCommunication.Serializing;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Pins that encoding the REQUEST answers to <c>ThrowErrorOnSerializationError</c> and nothing else.
/// <para>
/// It used to read <c>ThrowErrorOnDeserializationError</c>, the response-side flag. A caller that turned
/// that off to tolerate an unreadable ack (a cache write client) also had its request-encoding
/// failures turned into <c>null</c>, which <c>RestApiRequest</c> sends as an empty body — the cache service saw
/// <c>Content-Length: 0</c> and answered 400, with nothing in our log to say the request never encoded.
/// </para>
/// </summary>
public class SerializationFlagTests
{
    /// <summary>See <see cref="UnparseableResponseTests"/> for why this is assign-only.</summary>
    static SerializationFlagTests() => RestApiJsonSettings.Use(new JsonSerializerSettings());

    private sealed class Unencodable
    {
        public string Value => throw new InvalidOperationException("cannot encode");
    }

    private static RestApiTransmitOptions Options(bool throwOnSerialization, bool throwOnDeserialization)
        => new(null)
        {
            Serializer = RestApiSerializerType.Json,
            ThrowErrorOnSerializationError = throwOnSerialization,
            ThrowErrorOnDeserializationError = throwOnDeserialization,
        };

    [Fact]
    public void Request_encoding_failure_still_throws_when_only_the_response_flag_is_off()
        => Assert.Throws<RestApiSerializationException<Unencodable>>(() =>
            RestApiSerializeHelper.Serialize(Options(throwOnSerialization: true, throwOnDeserialization: false), new Unencodable()));

    [Fact]
    public void Request_encoding_failure_is_swallowed_only_when_the_request_flag_is_off()
        => Assert.Null(
            RestApiSerializeHelper.Serialize(Options(throwOnSerialization: false, throwOnDeserialization: true), new Unencodable()));
}
