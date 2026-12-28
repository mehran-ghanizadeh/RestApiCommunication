namespace RestApiCommunication.Constants;

/// <summary>
/// Names of the request headers that carry the real target URL when a request is routed through a
/// relay proxy (<see cref="RestApiClientOptions.ProxyUrl"/>).
/// </summary>
/// <remarks>
/// When <c>ProxyUrl</c> is set, the request URI is replaced with the proxy address and the original,
/// URL-encoded target is sent in a header named <see cref="Prefix"/> — or, when that value is longer
/// than 200 characters, split across <c>{Prefix}-segments-0</c>, <c>{Prefix}-segments-1</c>, ...
/// Headers starting with the prefix are always left out of the request log.
/// </remarks>
public static class RestApiProxyHeaderOptions
{
    /// <summary>The prefix used unless the application sets another one.</summary>
    public const string DefaultPrefix = "x-proxy";

    private static string _prefix = DefaultPrefix;

    /// <summary>
    /// Header-name prefix. Defaults to <see cref="DefaultPrefix"/> (<c>x-proxy</c>). Set it once during
    /// startup, before the first proxied request, to whatever prefix the relay proxy expects.
    /// </summary>
    /// <exception cref="ArgumentException">The value is null, empty or white space.</exception>
    public static string Prefix
    {
        get => Volatile.Read(ref _prefix);
        set
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new ArgumentException("The proxy header prefix cannot be empty.", nameof(value));
            Volatile.Write(ref _prefix, value.Trim());
        }
    }
}
