namespace RestApiCommunication.Model;

/// <summary>
/// Process-wide kill-switch for masking sensitive values in logged request/response bodies.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a static rather than a configuration read:</b> this library does not read configuration
/// itself, so it stays free of any dependency on a host's configuration infrastructure.
/// Each host sets this once at startup from the
/// <c>RestApiMaskSensitiveBodyValues</c> key via its own typed configuration — the
/// composition root references both sides, so the key stays declared in the one catalog without the
/// library acquiring a dependency.
/// </para>
/// <para>
/// <b>Default is on.</b> This exists to turn masking OFF in an emergency — a remote service whose payloads
/// mask badly enough to make a live incident unreadable — never to have to turn it on. Turning it off
/// puts credentials, API keys and session tokens back into files any user who can reach
/// <c>/Developer/Log</c> is able to read.
/// </para>
/// </remarks>
public static class RestApiLogMaskingOptions
{
    public static bool MaskBodies { get; set; } = true;
}
