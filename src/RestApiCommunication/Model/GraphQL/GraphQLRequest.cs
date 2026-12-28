namespace RestApiCommunication.Model.GraphQL
{
    public class GraphQLRequest
    {
        /// <summary>
        /// The GraphQL query or mutation as a string.
        /// </summary>
        [JsonProperty("query")]
        public string Query { get; set; }

        /// <summary>
        /// A dictionary of variables for the GraphQL query.
        /// </summary>
        [JsonProperty("variables")] 
        public Dictionary<string, object> Variables { get; set; } = [];

        /// <summary>
        /// The operation name to execute in the query (optional).
        /// </summary>
        [JsonProperty("operationName", NullValueHandling = NullValueHandling.Ignore)]
        public string OperationName { get; set; }
    }
}
