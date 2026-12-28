using Formatting = Newtonsoft.Json.Formatting;
namespace RestApiCommunication.Serializing.Serializers;

internal static partial class JsonCustomSerializer
{
    internal static string Serialize<T>(T obj, IRestApiTransmitOptions transmitOptions) 
        => JsonConvert.SerializeObject(obj, RestApiJsonSettings.Default);

    // The LooksLikeJson guard is not an optimisation: a body that is not JSON at all — a proxy's HTML
    // error page, an empty response — must not reach Newtonsoft, which would throw on it.
    //
    // It used to answer `default` for both of those, which made them the same value as "the vendor has
    // nothing for you" and silently bypassed ThrowErrorOnDeserializationError. They are now told apart:
    // nothing arrived answers default, an unreadable answer raises, and RestApiSerializeHelper decides
    // whether the operation wants that raise as a failure or back as default. Callers downstream are
    // still written against default and keep receiving it unless they opt in.
    internal static T Deserialize<T>(string serialized, IRestApiTransmitOptions transmitOptions)
    {
        if (!RestApiJsonSettings.LooksLikeJson(serialized))
        {
            // Nothing arrived. An empty body has its own exception raised in RestApiClient under
            // ThrowErrorOnEmptyResponse, before this runs, so claiming "the vendor answered and we did
            // not understand it" here would be a second, wrong story about the same failure.
            if (string.IsNullOrWhiteSpace(serialized))
                return default;

            throw RestApiUnparseableBodyException.NotJson(serialized);
        }

        var response = typeof(T) == typeof(JObject) ?
             (T)JsonConvert.DeserializeObject(serialized, RestApiJsonSettings.Default) :
             JsonConvert.DeserializeObject<T>(serialized, RestApiJsonSettings.Default);
        return response;
    }

    internal static T DeserializeArrayUsingStream<T>(string serialized, IRestApiTransmitOptions transmitOptions)
    {
        var t = typeof(T);
        if (!t.IsGenericType || t.GetGenericTypeDefinition() != typeof(List<>))
            throw new NotSupportedException();

        var itemType = t.GenericTypeArguments[0];
        var genericListType = typeof(List<>).MakeGenericType(itemType);
        var list = (IList)Activator.CreateInstance(genericListType);

        using (var stringReader = new StringReader(serialized))
        using (var jsonReader = new JsonTextReader(stringReader))
        {
            var serializer = new JsonSerializer();

            // The root has to BE an array, and checking that is this deserializer's job because it is the
            // only place that knows. Walking straight into the token loop below matched a root OBJECT on
            // its first StartObject and deserialized the whole body as one element -- every field at its
            // default, since the contract sets MissingMemberHandling.Ignore -- and matched nothing at all
            // for a root SCALAR, which answered an empty list. Both reached the caller as data the vendor
            // had sent. Neither is something the LooksLikeJson guard could catch: both ARE JSON, and what
            // is wrong is the shape, not the syntax.
            if (!jsonReader.Read())
                return (T)list;

            // The vendor said "nothing", in JSON, unambiguously. That is an answer, not a shape error.
            if (jsonReader.TokenType == JsonToken.Null)
                return (T)list;

            if (jsonReader.TokenType != JsonToken.StartArray)
            {
                // The token NAME only -- never the body. RestApiSerializeHelper wraps this as the inner of
                // a RestApiDeserializationException<T>, and that inner's message is what
                // the base client layer.SummariseFailureText persists to ErrorDetails.
                throw new JsonSerializationException(
                    $"Expected a JSON array at the root, found {jsonReader.TokenType}.");
            }

            while (jsonReader.Read())
            {
                if (jsonReader.TokenType == JsonToken.StartObject)
                    list.Add(serializer.Deserialize(jsonReader, itemType));

                if (jsonReader.TokenType == JsonToken.EndArray)
                    break;
            }
        }

        return (T)list;
    }

    internal static T DeserializeArrayUsingRegex<T>(string serialized, IRestApiTransmitOptions transmitOptions)
    {
        var t = typeof(T);
        if (!t.IsGenericType || t.GetGenericTypeDefinition() != typeof(List<>))
            throw new NotSupportedException();

        var itemType = t.GenericTypeArguments[0];
        var genericListType = typeof(List<>).MakeGenericType(itemType);
        var list = (IList)Activator.CreateInstance(genericListType);

        // Explicitly Match, not var: MatchCollection's public GetEnumerator() is the NON-generic one
        // (IEnumerable<Match> is implemented explicitly), so `var` here binds to object.
        foreach (Match match in TopLevelObjects().Matches(serialized))
        {
            list.Add(JsonConvert.DeserializeObject(match.Groups["data"].Value, itemType, RestApiJsonSettings.Default));
        }

        return (T)list;
    }

    /// <remarks>
    /// <b>This pattern cannot match a nested object.</b> <c>[^}]+</c> stops at the first closing brace,
    /// so an array element containing a child object is captured truncated and fails to deserialize —
    /// the element is silently dropped rather than reported. That is pre-existing behaviour of this
    /// deliberately-named fallback (<see cref="DeserializeArrayUsingStream{T}"/> is the correct reader);
    /// widening it would change what every remote service bound to this path receives, so it is left as-is
    /// and recorded here instead.
    /// </remarks>
    [GeneratedRegex(@"(?<data>\{[^\}]+\})")]
    private static partial Regex TopLevelObjects();
}