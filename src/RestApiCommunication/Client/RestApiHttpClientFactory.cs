using System.Collections.Concurrent;

namespace RestApiCommunication.Client;
#nullable enable

public static class RestApiHttpClientFactory
{
    private static readonly ConcurrentDictionary<string, HttpClient> _httpClients = new ConcurrentDictionary<string, HttpClient>();

    public static HttpClient CreateClient(RestApiClientOptions options)
    {
        // Pool identity must cover every option the handler is built from, or two callers wanting
        // different TLS/decompression/redirect behaviour silently share one handler.
        var key = options.HttpClientPoolKey;
        return _httpClients.GetOrAdd(key, _ =>
        {
            HttpMessageHandler handler = options.ToHttpMessageHandler();


            var client = new HttpClient(handler)
            {
                // No client-level timeout: RestApiClientHelper.SendWithTimeoutAndCancellationAsync owns the
                // deadline per request (transmit > client options > 180s fallback) via a linked CTS plus a
                // watchdog race. A fixed 5 minutes here was a second, invisible ceiling — a remote service whose
                // configured SearchTimeOut/RequestTimeOut exceeded it was silently truncated, surfacing as a
                // RestApiTimeoutException indistinguishable from its own deadline being reached.
                Timeout = System.Threading.Timeout.InfiniteTimeSpan
            };

            return client;
        });
    }
}
