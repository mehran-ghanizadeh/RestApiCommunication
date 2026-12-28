using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RestApiCommunication.Constants;
internal static class RestApiStringConstants
{
    internal const string br = "\r\n";
    internal const string br2 = "\r\n\r\n";

    /// <summary>
    /// Header name (and segment-chunk prefix) carrying the proxified target URL.
    /// Sent over the wire, but suppressed from all log output so the proxy mechanism never surfaces.
    /// Current value of <see cref="RestApiProxyHeaderOptions.Prefix"/> (default <c>x-proxy</c>).
    /// </summary>
    internal static string ProxyHeaderPrefix => RestApiProxyHeaderOptions.Prefix;

    internal static bool IsProxyHeader(string name) =>
        name is not null && name.StartsWith(ProxyHeaderPrefix, StringComparison.OrdinalIgnoreCase);
}
