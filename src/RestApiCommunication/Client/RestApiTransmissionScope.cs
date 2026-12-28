using System.Threading;

namespace RestApiCommunication.Client;

/// <summary>
/// Ambient record of what the transport observed during the current logical operation: whether any
/// request was handed over, and whether any answer came back in a form we could not parse.
/// </summary>
/// <remarks>
/// An exception type alone cannot answer "could the vendor have committed anything?". A remote service
/// operation is usually several vendor calls — pay, then reserve, then confirm — so a request-side
/// failure on the *third* call says nothing about what the first two already did. Callers that need
/// that answer open a scope around the whole operation and read <see cref="Scope.AnyTransmitted"/>;
/// the transport marks the scope the moment a request is handed to <c>HttpClient.SendAsync</c>.
/// <para>
/// <see cref="Scope.AnyUnparseableResponse"/> answers the other half of the same question, and it is
/// the half that used to be unanswerable. <c>Serializing.RestApiJsonSettings.LooksLikeJson</c> is
/// consulted before Newtonsoft is handed anything, so a body that is not JSON at all — a proxy's HTML
/// error page, a gateway 502 — deserialized to <c>default</c> without raising. "The vendor has nothing
/// for you" and "the vendor answered and we did not understand it" arrived as the same <c>null</c>,
/// and on the money path those mean opposite things: the second one says the request was delivered and
/// the outcome is unknown. Recording it costs an increment, changes no behaviour on its own, and is
/// what lets a caller stop inferring the difference from a null it cannot interrogate.
/// </para>
/// <para>
/// <see cref="UnparseableResponseIsTransportFailure"/> is the policy that turns the record into an
/// answer. An operation opens its scope with it set, and every deserialization inside raises the
/// failure it always was instead of returning <c>default</c> — which is what lets the remote service base
/// layer cover a whole <c>Book</c>/<c>OrderTicket</c> with one line, without reaching into the
/// per-call transmit options each remote service's client builds for itself.
/// </para>
/// <para>
/// The state lives in an <see cref="AsyncLocal{T}"/> box so it flows into the async call graph below
/// the scope while mutations remain visible to the frame that opened it. Marking outside a scope is a
/// no-op, so nothing else in the solution has to know this type exists.
/// </para>
/// </remarks>
public static class RestApiTransmissionScope
{
    private sealed class Observations
    {
        public int TransmittedCount;
        public int UnparseableCount;

        /// <summary>
        /// Immutable for the scope's lifetime: the opening frame decides the policy, and nothing below
        /// it may widen or narrow what the operation promised.
        /// </summary>
        public bool UnparseableIsTransportFailure;
    }

    private static readonly AsyncLocal<Observations> current = new();

    /// <summary>
    /// Starts a new operation scope. Disposing restores the enclosing one, so nesting is safe.
    /// </summary>
    /// <param name="unparseableResponseIsTransportFailure">
    /// When true, a response body the deserializer cannot parse raises
    /// <c>RestApiDeserializationException&lt;T&gt;</c> inside this operation rather than answering
    /// <c>default</c>. Off by default, because a read path that reads an error page as "no result" is
    /// behaving correctly and turning it into an exception would convert a silent empty result into a
    /// thrown one.
    /// </param>
    public static Scope Begin(bool unparseableResponseIsTransportFailure = false) =>
        new(unparseableResponseIsTransportFailure);

    /// <summary>
    /// Records that a request has been handed to the transport. No-op when no scope is open.
    /// </summary>
    public static void MarkTransmitted()
    {
        if (current.Value is { } observations)
            Interlocked.Increment(ref observations.TransmittedCount);
    }

    /// <summary>
    /// Records that an answer arrived in a form the deserializer could not parse. No-op when no scope
    /// is open.
    /// </summary>
    /// <remarks>
    /// Unconditional, and separate from <see cref="UnparseableResponseIsTransportFailure"/> on purpose:
    /// an operation that does not want the exception may still want to know, and a policy that only
    /// recorded what it also threw could never be rolled out by observation first.
    /// </remarks>
    public static void MarkUnparseableResponse()
    {
        if (current.Value is { } observations)
            Interlocked.Increment(ref observations.UnparseableCount);
    }

    /// <summary>
    /// True only when a scope is open AND nothing has been transmitted inside it.
    /// </summary>
    /// <remarks>
    /// Outside a scope this is deliberately <c>false</c>: nothing was observed, so nothing may be
    /// claimed. Every caller reads this to decide whether a failure is safe to report as a definitive
    /// failure, and "we did not look" must never be mistaken for "nothing happened".
    /// </remarks>
    public static bool NothingTransmittedInCurrentOperation =>
        current.Value is { } observations && Volatile.Read(ref observations.TransmittedCount) == 0;

    /// <summary>
    /// True when a scope is open AND at least one answer inside it could not be parsed.
    /// </summary>
    /// <remarks>
    /// Outside a scope this is <c>false</c> for the same reason as
    /// <see cref="NothingTransmittedInCurrentOperation"/>: nothing was observed, so nothing is claimed.
    /// </remarks>
    public static bool AnyUnparseableResponseInCurrentOperation =>
        current.Value is { } observations && Volatile.Read(ref observations.UnparseableCount) > 0;

    /// <summary>
    /// The current operation's policy for a body it cannot parse. <c>false</c> outside a scope, so the
    /// transport's default behaviour is unchanged everywhere that does not open one.
    /// </summary>
    public static bool UnparseableResponseIsTransportFailure =>
        current.Value is { } observations && observations.UnparseableIsTransportFailure;

    /// <summary>
    /// One operation's transmission record. Disposing restores the enclosing scope.
    /// </summary>
    public sealed class Scope : IDisposable
    {
        private readonly Observations observations;
        private readonly Observations previous;

        internal Scope(bool unparseableResponseIsTransportFailure)
        {
            observations = new Observations { UnparseableIsTransportFailure = unparseableResponseIsTransportFailure };
            previous = current.Value;
            current.Value = observations;
        }

        public bool AnyTransmitted => Volatile.Read(ref observations.TransmittedCount) > 0;

        /// <summary>
        /// Whether any answer inside this operation arrived in a form the deserializer could not parse.
        /// </summary>
        public bool AnyUnparseableResponse => Volatile.Read(ref observations.UnparseableCount) > 0;

        public void Dispose() => current.Value = previous;
    }
}
