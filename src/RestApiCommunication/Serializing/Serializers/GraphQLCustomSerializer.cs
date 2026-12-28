using RestApiCommunication.Model.GraphQL;
using Formatting = Newtonsoft.Json.Formatting;

namespace RestApiCommunication.Serializing.Serializers;
internal static class GraphQLCustomSerializer
{
    internal static string Serialize<T>(T obj, IRestApiTransmitOptions transmitOptions) 
        => JsonConvert.SerializeObject(
            new GraphQLRequest
            {
                Query = (obj is ISerializable serializable) ? serializable.Serialize() : null,
                Variables = []
            },
            // Compact for the same reason as JsonCustomSerializer: the viewer beautifies on read.
            RestApiJsonSettings.Default);

    internal static T Deserialize<T>(string serialized, IRestApiTransmitOptions transmitOptions)
    {
        // Matches the JSON serializer's contract, which this shares the shape check with: nothing
        // arrived answers default, an unreadable answer raises and RestApiSerializeHelper decides what
        // the operation wants done with it. Before either, this dereferenced the null the check
        // produced and raised a NullReferenceException.
        if (!RestApiJsonSettings.LooksLikeJson(serialized))
        {
            if (string.IsNullOrWhiteSpace(serialized))
                return default;

            throw RestApiUnparseableBodyException.NotJson(serialized);
        }

        var wrapper = JsonConvert.DeserializeObject<GraphQLResponse<T>>(serialized, RestApiJsonSettings.Default);

        if (wrapper?.Errors is not null && wrapper.Errors.Any())
        {
            var errors = string.Join("\n", wrapper.Errors.Select(q => q.Message));
            throw new RestApiDeserializationException<T>(serialized, new Exception(errors));
        }

        return wrapper is null ? default : wrapper.Data;
    }
}