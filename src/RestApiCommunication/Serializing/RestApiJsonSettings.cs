namespace RestApiCommunication.Serializing;

/// <summary>
/// The JSON contract every payload this project serializes and deserializes is handled with, supplied
/// from outside rather than referenced.
/// </summary>
/// <remarks>
/// <para>
/// The settings themselves — the converter list and <c>CustomContractResolver</c> that decide how a
/// decimal, a date or a <c>List&lt;T&gt;</c> crosses the wire — belong to the host application.
/// Referencing the host's JSON project would pull its dependencies (MongoDB, Entity Framework Core
/// and more) into this library for the sake of two calls. The contract is
/// <b>pushed in</b> instead, and this project keeps to Newtonsoft.Json.
/// </para>
/// <para>
/// <b>Every route into the serializers passes through a <see cref="Client.RestApiClientAbstractWrapper"/>
/// subclass</b>, and each of them calls <see cref="Use"/> from a static constructor, which the runtime
/// guarantees to run before the first instance of that type exists. That is what makes the settings
/// present by the time anything is serialized, with no startup hook for anyone to forget. The
/// serializers are <c>internal</c> and reached only through <c>RestApiClient</c>, which is itself only
/// constructed inside a wrapper — so there is no path around it.
/// </para>
/// <para>
/// <b>The convention is enforced at build time by <c>RAC001</c></b> (<c>RestApiJsonSettingsWiringAnalyzer</c>):
/// a class deriving directly from the wrapper without such a static constructor does not compile. It had
/// to be, because the value is process-wide: a wrapper that forgets works on every host where another
/// wrapper ran first, and fails only where it is the first — one cache write client did exactly
/// that on its dedicated consumer host.
/// </para>
/// <para>
/// <b>Unset therefore means a wrapper was added without wiring it</b>, and that throws rather than
/// quietly falling back. Newtonsoft's defaults are not these settings: nulls would be emitted where
/// they are currently omitted, the resolver's <c>List&lt;T&gt;</c> handling would be gone, and dates
/// would be reinterpreted. That difference is invisible in a build, invisible in a test, and surfaces
/// as a remote service rejecting a request — so failing loudly on the first call is the cheaper outcome.
/// </para>
/// </remarks>
public static class RestApiJsonSettings
{
    private static JsonSerializerSettings _default;

    /// <summary>
    /// Hands this project the application's JSON contract. Idempotent and safe to call from every
    /// wrapper's static constructor — a generic wrapper's runs once per closed type, and later calls
    /// simply reassign the same instance.
    /// </summary>
    /// <remarks>
    /// One settings object, not two. An indented pair was passed alongside this one and used for
    /// serialization, which spent whitespace on every remote service request and on every byte of every
    /// capture to pretty-print something no human reads in that form — the HTML viewer re-indents JSON
    /// and XML into a collapsible tree on the way out. Serialization is compact now, so the second
    /// object had no reader and is gone rather than left as a knob that does nothing.
    /// </remarks>
    public static void Use(JsonSerializerSettings settings) =>
        _default = settings ?? throw new ArgumentNullException(nameof(settings));

    internal static JsonSerializerSettings Default => _default ?? throw NotConfigured();

    private static InvalidOperationException NotConfigured() =>
        new($"{nameof(RestApiJsonSettings)}.{nameof(Use)}(...) was never called, so this project has no "
            + "JSON contract to serialize with. Every RestApiClientAbstractWrapper subclass is expected "
            + "to call it from a static constructor (RAC001) — a wrapper has most likely been compiled "
            + "without the in-house analyzers, or something serialized outside a wrapper. Serializing with Newtonsoft's defaults instead would quietly change what goes on the "
            + "wire to remote services, so this throws.");

    /// <summary>
    /// Whether <paramref name="s"/> is shaped like JSON at all.
    /// </summary>
    /// <remarks>
    /// Carried across with the settings because it is <b>behaviour, not configuration</b>: the
    /// deserializers return <c>default</c> for a body that is not JSON — a proxy's HTML error page, an
    /// empty response — where handing it to Newtonsoft would throw. Leaving this behind in JsonExtensions
    /// would have turned every malformed remote service response into an exception.
    /// </remarks>
    internal static bool LooksLikeJson(string s)
    {
        if (string.IsNullOrWhiteSpace(s))
            return false;

        var t = s.AsSpan().Trim();
        var first = t[0];
        var last = t[^1];

        if (first == '{' && last == '}') return true;
        if (first == '[' && last == ']') return true;
        if (first == '"' && last == '"') return true;
        if (first == '-' || (first >= '0' && first <= '9')) return true;

        return first switch
        {
            't' => t.SequenceEqual("true".AsSpan()),
            'f' => t.SequenceEqual("false".AsSpan()),
            'n' => t.SequenceEqual("null".AsSpan()),
            _ => false,
        };
    }
}
