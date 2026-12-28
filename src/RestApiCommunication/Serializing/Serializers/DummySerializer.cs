namespace RestApiCommunication.Serializing.Serializers;

internal static class DummySerializer
{
    internal static string Serialize<T>(T obj, IRestApiTransmitOptions transmitOptions) 
        => null;

    internal static T Deserialize<T>(string serialized, IRestApiTransmitOptions transmitOptions) 
        => default(T);
}
