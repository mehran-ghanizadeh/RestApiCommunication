namespace RestApiCommunication.Model.GraphQL
{
    /// <summary>
    /// Represents an individual error in a GraphQL response.
    /// </summary>
    public class GraphQLError
    {
        /// <summary>
        /// The error message provided by the GraphQL server.
        /// </summary>
        public string Message { get; set; }

        /// <summary>
        /// The locations in the query where the error occurred.
        /// </summary>
        public List<Location> Locations { get; set; } = new();

        /// <summary>
        /// The path in the query where the error occurred.
        /// </summary>
        public List<object> Path { get; set; } = new();

        /// <summary>
        /// Additional error-specific details, if available.
        /// </summary>
        public Dictionary<string, object> Extensions { get; set; } = new();
    }
}
