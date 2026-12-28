using Formatting = Newtonsoft.Json.Formatting;
namespace RestApiCommunication.Serializing.Serializers;

internal static class BasicCustomSerializer
{
    internal static string Serialize<T>(T obj, IRestApiTransmitOptions transmitOptions)
    {
        if (obj is ISerializable serializable)
            return serializable.Serialize();

        return null;
    }
}
