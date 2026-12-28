namespace RestApiCommunication.Serializing.Serializers;

internal static class FormUrlEncodedCustomSerializer
{
    internal static string Serialize<T>(T obj, IRestApiTransmitOptions transmitOptions)
    {
        if (obj is FormUrlEncodedSerializable formSerializable)
            return formSerializable.Serialize();
        
        if (obj is ISerializable serializable)
            return serializable.Serialize();

        if (obj is IEnumerable<KeyValuePair<string, string>> objx)
        {
            // RunSync, not .Result: FormUrlEncodedContent is already buffered so neither blocks, but
            // .Result wraps a failure in AggregateException while every other sync-over-async call site
            // in this library unwraps through RunSync. Disposed because HttpContent owns a byte[].
            using var encodedContent = new FormUrlEncodedContent(objx);
            return encodedContent.ReadAsStringAsync().RunSync();
        }

        return null;
    }

  
}