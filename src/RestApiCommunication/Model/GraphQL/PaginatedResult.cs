namespace RestApiCommunication.Model.GraphQL
{
    /// <summary>
    /// Represents a wrapper for paginated data in a GraphQL response.
    /// </summary>
    /// <typeparam name="T">The type of the items in the paginated list.</typeparam>
    public class PaginatedResult<T>
    {
        /// <summary>
        /// The list of items on the current page.
        /// </summary>
        public List<T> Items { get; set; } = new();

        /// <summary>
        /// The pagination information for the current result set.
        /// </summary>
        public PaginationInfo PageInfo { get; set; }
    }
}
