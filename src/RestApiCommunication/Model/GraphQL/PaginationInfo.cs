using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RestApiCommunication.Model.GraphQL;

/// <summary>
/// Represents the pagination information in a GraphQL response.
/// </summary>
public class PaginationInfo
{
    /// <summary>
    /// The cursor pointing to the start of the current page.
    /// </summary>
    public string StartCursor { get; set; }

    /// <summary>
    /// The cursor pointing to the end of the current page.
    /// </summary>
    public string EndCursor { get; set; }

    /// <summary>
    /// Indicates whether there is a next page available.
    /// </summary>
    public bool HasNextPage { get; set; }

    /// <summary>
    /// Indicates whether there is a previous page available.
    /// </summary>
    public bool HasPreviousPage { get; set; }
}
