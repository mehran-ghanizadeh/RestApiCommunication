namespace RestApiCommunication.Model;
public class RestApiResponse : RestApiMessage
{
    public long? ContentLength => Content?.Length ?? 0;
    public HttpStatusCode StatusCode { get; set; }
    public bool IsSuccessStatusCode { get; set; }

    /// <summary>
    /// Method, scheme, host and path of the request this answered — never its query string.
    /// </summary>
    /// <remarks>
    /// Carried on the response because the exception-handle policies are handed a
    /// <see cref="RestApiResponse"/> and nothing else. Without this they could not name the upstream
    /// they were throwing about, which is why four flight ticketing call sites logged 754 transmit
    /// failures a day that no reader could attribute to a remote service. Widening
    /// <c>RestApiExceptionHandlePolicy.HandleResponse</c> to take the request as well would have
    /// changed a public abstract every custom policy overrides; one additive property does not.
    /// </remarks>
    public string RequestTarget { get; set; }

    /// <summary>
    /// Builds the typed response from a message whose body the CALLER has already decoded.
    /// <para>
    /// This must never read <see cref="HttpResponseMessage.Content"/> itself. The body is decoded once
    /// per call in <c>RestApiClient</c> and handed to both the log dump and this factory; every extra
    /// read is a fresh <c>byte[]</c> plus a fresh string of the whole payload, which for a multi-MB
    /// remote service response lands on the large-object heap.
    /// </para>
    /// </summary>
    /// <param name="materializedBody">
    /// The already-decoded body, or <c>null</c> when the caller deliberately did not read it
    /// (<c>CompletionOption = ResponseHeadersRead</c>).
    /// </param>
    internal static RestApiResponse FromInternalHttpResponseMessage(HttpResponseMessage response, string materializedBody)
    {
        var content = response.Content;

        return new()
        {
            Content = materializedBody,
            Encoding = content.GetEncoding(),
            StatusCode = response.StatusCode,
            IsSuccessStatusCode = response.IsSuccessStatusCode,
            RequestTarget = response.RequestMessage.DescribeTarget(),
            Headers = [.. Enumerable
                 .Empty<(string name, string value)>()
                 .Concat(response.Headers.SelectMany(kvp => kvp.Value.Select(v => (name: kvp.Key, value: v))))
                 .Concat(content.Headers.SelectMany(kvp => kvp.Value.Select(v => (name: kvp.Key, value: v))))
                 .Aggregate(
                     seed: new List<RestApiHeader>(),
                     func: (list, pair) => { list.Add(new RestApiHeader(pair.name, pair.value)); return list; },
                     resultSelector: list => list
                 )]
        };
    }
}
