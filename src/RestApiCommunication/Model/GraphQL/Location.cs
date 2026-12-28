namespace RestApiCommunication.Model.GraphQL
{
    /// <summary>
    /// Represents a location in the GraphQL query where an error occurred.
    /// </summary>
    public class Location
    {
        /// <summary>
        /// The line number of the error in the query.
        /// </summary>
        public int Line { get; set; }

        /// <summary>
        /// The column number of the error in the query.
        /// </summary>
        public int Column { get; set; }
    }
}
