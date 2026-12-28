using System;
using System.Globalization;
using System.Security.Authentication;
using System.Text;

namespace RestApiCommunication.Utilities;

/// <summary>
/// The facts a cURL repro needs that are NOT recoverable from the logged request — they come from the
/// <see cref="System.Net.Http.HttpClient"/> and <c>RestApiClientOptions</c>, not from the
/// <see cref="System.Net.Http.HttpRequestMessage"/>.
/// </summary>
/// <remarks>
/// <para>
/// One type owns both ends of the <c>Transmit:</c> line format — <see cref="ToLogLine"/> writes it,
/// <see cref="TryParse"/> reads it — so the writer in <c>RestApiRequestExtensions</c> and the reader
/// in <c>LogHtmlRenderer</c> cannot drift apart. Everything else a cURL needs (method, URL,
/// headers, body, User-Agent) already appears in the log's own sections and is read back from there.
/// </para>
/// </remarks>
public readonly struct CurlTransmitFacts(
    int? timeoutSeconds = null,
    SslProtocols tls = SslProtocols.None,
    bool insecure = false,
    bool proxy = false,
    bool graphQl = false)
{
    /// <summary>The section label, shared by the writer and the renderer.</summary>
    public const string SectionLabel = "Transmit:";

    public int? TimeoutSeconds { get; } = timeoutSeconds;
    public SslProtocols Tls { get; } = tls;
    public bool Insecure { get; } = insecure;
    public bool Proxy { get; } = proxy;
    public bool GraphQl { get; } = graphQl;

    /// <summary>
    /// The line body, or null when every fact is default — in which case no section is written at all,
    /// so an ordinary capture simply loses a section rather than gaining a noise line.
    /// </summary>
    public string ToLogLine()
    {
        var sb = new StringBuilder();

        if (TimeoutSeconds is { } timeout)
            Append(sb, $"timeout={timeout.ToString(CultureInfo.InvariantCulture)}");

        var tls = Tls switch
        {
            SslProtocols.Tls13 => "1.3",
            SslProtocols.Tls12 => "1.2",
            _ => null
        };

        if (tls is not null) Append(sb, $"tls={tls}");
        if (Insecure) Append(sb, "insecure=1");
        if (Proxy) Append(sb, "proxy=1");
        if (GraphQl) Append(sb, "ser=GraphQL");

        return sb.Length == 0 ? null : sb.ToString();

        static void Append(StringBuilder sb, string part)
        {
            if (sb.Length > 0) sb.Append("; ");
            sb.Append(part);
        }
    }

    /// <summary>
    /// Parses a line written by <see cref="ToLogLine"/>. Unknown keys are ignored rather than fatal, so
    /// a capture written by a newer build still renders on an older one.
    /// </summary>
    public static bool TryParse(string line, out CurlTransmitFacts facts)
    {
        facts = default;

        if (string.IsNullOrWhiteSpace(line))
            return false;

        int? timeout = null;
        var tls = SslProtocols.None;
        bool insecure = false, proxy = false, graphQl = false, any = false;

        foreach (var raw in line.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = raw.IndexOf('=');
            if (eq <= 0)
                continue;

            var key = raw[..eq].Trim();
            var value = raw[(eq + 1)..].Trim();

            switch (key)
            {
                case "timeout" when int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed):
                    timeout = parsed;
                    any = true;
                    break;

                case "tls":
                    tls = value switch
                    {
                        "1.3" => SslProtocols.Tls13,
                        "1.2" => SslProtocols.Tls12,
                        _ => SslProtocols.None
                    };
                    any |= tls != SslProtocols.None;
                    break;

                case "insecure":
                    insecure = value == "1";
                    any |= insecure;
                    break;

                case "proxy":
                    proxy = value == "1";
                    any |= proxy;
                    break;

                case "ser":
                    graphQl = value == "GraphQL";
                    any |= graphQl;
                    break;
            }
        }

        if (!any)
            return false;

        facts = new CurlTransmitFacts(timeout, tls, insecure, proxy, graphQl);
        return true;
    }
}
