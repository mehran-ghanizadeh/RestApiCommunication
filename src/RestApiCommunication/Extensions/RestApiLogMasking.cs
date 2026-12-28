using System;

namespace RestApiCommunication.Extensions;

/// <summary>
/// Applies <see cref="SensitiveBodyMasker"/> to a logged body, subject to three gates: the
/// compile-time <c>DEBUG_BYPASS_SENSITIVE_BODY_MASKING</c> constant (developer-local, never
/// in a Release build), the process-wide <see cref="RestApiLogMaskingOptions.MaskBodies"/> switch, and
/// a per-call opt-out.
/// </summary>
/// <remarks>
/// This wrapper lives here rather than on <see cref="SensitiveBodyMasker"/> itself so that the masker
/// stays a dependency-free primitive: an inbound API capture
/// calls it directly and has no business inheriting a switch named for remote service transmit options.
/// </remarks>
public static class RestApiLogMasking
{
    /// <param name="skip">The per-call opt-out, from <c>RestApiClientOptions.SkipBodyMasking</c>.</param>
    /// <remarks>
    /// <b>This never throws.</b> The callers are log dumps reached from
    /// <c>RestApiClient.OnBeforeRequestAsync</c>/<c>OnAfterResponseAsync</c>, which run inside
    /// <c>ExecuteAsync</c>'s try — and that catch rethrows. So an exception escaping the masker would
    /// not degrade one log line, it would fail the outbound remote service call itself, booking and ticketing
    /// traffic included. A hand-rolled span scanner over an arbitrary multi-megabyte third-party payload
    /// is not worth that risk, and the callers' own catch blocks cannot be the safety net because they
    /// call back into here.
    /// <para>
    /// But "rethrow and fail the booking" versus "write the unmasked body" is a false pair — there is a
    /// third answer, and it is strictly better than both. On a scanner fault the body is REPLACED by
    /// <see cref="MaskFailedPlaceholder"/>: <c>ExecuteAsync</c> stays alive AND the payload the caller
    /// asked to have sanitised does not reach a file served by <c>/Developer/Log</c>. A masker crash is
    /// a bug to fix, not a reason to publish the one thing this class exists to withhold, and the body
    /// it would have written is one whose parse just failed anyway.
    /// </para>
    /// <para>
    /// The placeholder in the file IS the signal. This class cannot reach a logger without the project
    /// references its remarks above rule out, so a visible marker in the capture is the reporting
    /// channel available to it.
    /// </para>
    /// </remarks>
    public static string MaskIfEnabled(string body, bool skip = false)
    {
#if DEBUG_BYPASS_SENSITIVE_BODY_MASKING
        // Developer-local escape hatch for the one case masking actively obstructs: a vendor
        // investigating a payment or credential-bearing exchange asks for the exact bytes we sent, and
        // a "***" in the capture reads to them as a field we never sent at all — which is how a masked
        // <CardNumber> comes back reported as a missing payment node.
        //
        // Two properties make this safe enough to exist. It is a COMPILE-TIME decision, so nothing a
        // deployed host is configured with can turn it on — RestApiLogMaskingOptions.MaskBodies is the
        // runtime switch and it cannot reach this. And the constant is only defined for
        // non-Release configurations only, so no Release binary
        // can carry the bypass at all.
        //
        // No #warning marks the enabled build: a build that treats warnings as errors
        // which would turn the reminder into a build failure and make the toggle unusable.
        //
        // Scope is the remote service transmit path only, matching the constant's name: an inbound API
        // capture calls SensitiveBodyMasker.Mask directly (PublicApiLoggingMiddleware) and is
        // unaffected, and HEADERS stay masked either way (SensitiveHttpKeyMasker), so even an unmasked
        // capture does not hand out our own API keys and remote service passwords.
        return body;
#else
        if (skip || !RestApiLogMaskingOptions.MaskBodies)
            return body;

        try
        {
            return SensitiveBodyMasker.Mask(body);
        }
        catch (Exception)
        {
            return MaskFailedPlaceholder;
        }
#endif
    }

    /// <summary>
    /// Stands in for a body the masker could not scan — the remote service writers' name for
    /// <see cref="SensitiveBodyMasker.MaskFailedPlaceholder"/>, which the public-API writer guards its
    /// own <see cref="SensitiveBodyMasker.Mask"/> calls with. One spelling, so a reader who finds the
    /// marker does not have to know which writer produced the file.
    /// </summary>
    public const string MaskFailedPlaceholder = SensitiveBodyMasker.MaskFailedPlaceholder;
}
