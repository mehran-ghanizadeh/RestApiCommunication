using System.Net;
namespace RestApiCommunication.Exceptions;

/// <summary>Thrown when a call answered with an empty body where one was required.</summary>
/// <remarks>
/// The message names the status and the upstream (method, scheme, host and path, never the query) so
/// an empty answer is attributable from the log alone — the same rule as
/// <see cref="RestApiTransmitFailedException"/>.
/// Both are appended after the fixed text, because <c>ErrorService.GetByErrorCode</c> matches a
/// remote service error by message prefix.
/// </remarks>
public class RestApiEmptyResponseException(string rawRequest = null, HttpStatusCode? statusCode = null, string target = null)
    : RestApiException(Describe(statusCode, target))
{
    public string RawRequest { get; set; } = rawRequest;

    private static string Describe(HttpStatusCode? statusCode, string target)
    {
        var message = $"{typeof(RestApiEmptyResponseException).Name}:: response is empty";

        if (statusCode is { } status)
            message += $" :: HTTP {(int)status} {status}";

        if (!string.IsNullOrWhiteSpace(target))
            message += $" :: {target}";

        return message;
    }
}