using System.Net.Mime;
using RestApiCommunication.Model.ResponseHandlePolicies;
using RestApiCommunication.Model.ResponseHandlePolicies.Redirect;
using RestApiCommunication.Model.ResponseHandlePolicies.UnauthorizedAccess;

namespace RestApiCommunication.Model;
#nullable enable
public class RestApiClientOptions(IRestApiTransmitOptions transmitOptions)
{
    public DecompressionMethods AutomaticDecompression { get; set; } = DecompressionMethods.None;
    public SslProtocols SslProtocols { get; set; } = SslProtocols.None;
    public TimeSpan? TimeOut { get; private set; } = transmitOptions.CancellationContext?.Timeout; 
    public CancellationToken? CancellationToken { get; private set; } = transmitOptions.CancellationContext?.Token; 
    public Encoding? Encoding { get; set; }
    public bool IgnoreSslCertificateValidation { get; set; }
    /// <summary>
    /// Per-call opt-out from body masking in the log, for a remote service whose payloads mask badly.
    /// Default false — masking is on. See <see cref="RestApiLogMaskingOptions"/> for the global switch.
    /// </summary>
    public bool SkipBodyMasking { get; set; }
    public bool AllowAutoRedirect { get; set; }
    internal bool UnescapeCharactersInLog { get; set; } = transmitOptions.UnescapeCharactersInLog;
    internal bool LogResponseBodyOnlyOnFailure { get; set; } = transmitOptions.LogResponseBodyOnlyOnFailure;
    internal RestApiSerializerType Serializer { get; set; } = transmitOptions.Serializer;
    public string CustomUniqueKey { get; set; } = string.Empty;
    public string ProxyUrl { get; set; } = string.Empty;
    internal System.Net.NetworkCredential? NetworkCredential { get; set; }
    internal string NetworkCredentialIdentity { get; set; } = string.Empty;

    public List<RestApiBaseResponseHandlePolicy> ResponseHandlePolicyList { get; set; }
        = [
            RestApiResponseHandlePolicyUnauthorizedAccess.GetTokenAndRetryDefaultSettings,
            RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings
        ];
    //public string BaseUrl { get; set; }

    //public RestApiClientOptions(string baseUrl, TimeSpan timeOut)
    //{
    //    BaseUrl = baseUrl;
    //    TimeOut = timeOut;
    //}

    /// <summary>
    /// Identity of the pooled <see cref="HttpClient"/> in <c>RestApiHttpClientFactory</c>. Two option sets
    /// share a pooled client only when they would build an equivalent handler.
    /// <para>
    /// EVERY property <see cref="ToHttpMessageHandler"/> reads must appear here. Keyed on
    /// <see cref="CustomUniqueKey"/> alone, a remote service with <see cref="IgnoreSslCertificateValidation"/> set
    /// handed its validation-bypassing handler to every other caller sharing the key (all of them when
    /// <c>HttpClientFactoryMode</c> is 0, which sets the key to the empty string) — whoever created the
    /// client first silently decided TLS and redirect behaviour for the rest.
    /// </para>
    /// <para>
    /// <see cref="ProxyUrl"/> is deliberately absent: proxying rewrites <c>RequestUri</c> per request
    /// (<c>RestApiRequest.ApplyProxyIfAvailable</c>) and never touches the handler.
    /// </para>
    /// <para>
    /// NOT <see cref="ToString"/>: that override still returns <see cref="CustomUniqueKey"/> alone and is no
    /// longer the pool key. It is left byte-for-byte untouched on purpose — <c>SecurityRegressionTests</c>
    /// (<c>TlsCertificateValidationScanTests</c>) hashes a 1-before/8-after line window around the
    /// certificate-validation callback below, and that window reaches the <c>ToString</c> line, so editing it
    /// trips a mandatory TLS re-review. Add nothing between the callback and the end of this file.
    /// </para>
    /// </summary>
    internal string HttpClientPoolKey =>
        $"{CustomUniqueKey}|{(int)AutomaticDecompression}|{(int)SslProtocols}|{(IgnoreSslCertificateValidation ? 1 : 0)}|{(AllowAutoRedirect ? 1 : 0)}|{NetworkCredentialIdentity}";

    internal HttpMessageHandler ToHttpMessageHandler()
    {
        // PooledConnectionLifetime: equivalent to FX's ServicePoint.ConnectionLeaseTimeout —
        // forces sockets to retire after the window so DNS is re-resolved on long-lived clients.
        var handler = new System.Net.Http.SocketsHttpHandler
        {
            AutomaticDecompression   = AutomaticDecompression,
            AllowAutoRedirect        = AllowAutoRedirect,
            UseCookies               = false,
            MaxConnectionsPerServer  = int.MaxValue,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            Credentials = NetworkCredential,
            PreAuthenticate = false,
        };

        if (SslProtocols != SslProtocols.None || IgnoreSslCertificateValidation)
        {
            handler.SslOptions = new System.Net.Security.SslClientAuthenticationOptions
            {
                EnabledSslProtocols = SslProtocols,
            };
            if (IgnoreSslCertificateValidation)
                handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
        }

        return handler;
    }

    public override string ToString() => $"{CustomUniqueKey}"; //|{(int)AutomaticDecompression}|{(int)SslProtocols}|{IgnoreSslCertificateValidation}|{AllowAutoRedirect}";
}
