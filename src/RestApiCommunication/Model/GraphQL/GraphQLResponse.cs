namespace RestApiCommunication.Model.GraphQL
{
    public class GraphQLResponse<T>
    {
        /// <summary>
        /// The data returned by the GraphQL server.
        /// </summary>
        public T Data { get; set; }

        /// <summary>
        /// A list of errors returned by the GraphQL server, if any.
        /// </summary>
        public List<GraphQLError> Errors { get; set; } = new();

        /// <summary>
        /// Metadata or additional information about the response, if provided.
        /// </summary>
        public Dictionary<string, object> Extensions { get; set; } = new();

        /// <summary>
        /// Indicates if the response has any errors.
        /// </summary>
        public bool HasErrors => Errors?.Count > 0;
    }
}
