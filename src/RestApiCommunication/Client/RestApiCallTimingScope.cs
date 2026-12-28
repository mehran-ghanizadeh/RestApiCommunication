using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Threading;

#nullable enable

namespace RestApiCommunication.Client;

/// <summary>
/// Ambient per-batch record of where a remote service call's wall-clock went: waiting on the call-log
/// write, or waiting on the vendor.
/// </summary>
/// <remarks>
/// A fan-out can measure its own total, and <c>CallCounter</c> already carries each call's vendor
/// round-trip, but nothing records what a call spent BEFORE the send — which is exactly the interval
/// that consumed a 20-second deadline on 2026-09-08 while Booking itself answered in 264 ms. This
/// collects the two candidate intervals per call and lets the batch report percentiles once.
/// <para>
/// Deliberately aggregated, not per call. <c>CustomMessageInspector.CalculateIOWriteTime</c> is the
/// cautionary case: a per-call I/O line made one bulk job the platform's second-loudest signature at
/// 1,342 events in a day. A 7,939-call fan-out would be an order of magnitude worse.
/// </para>
/// <para>
/// The samples live in an <see cref="AsyncLocal{T}"/> box, so they flow into the async call graph below
/// the scope while remaining visible to the frame that opened it — the same shape, and the same reason,
/// as <see cref="RestApiTransmissionScope"/>. Recording outside a scope is a no-op, so every other
/// remote service call in the solution pays two <see cref="Stopwatch.GetTimestamp"/> reads and a null check.
/// </para>
/// </remarks>
public static class RestApiCallTimingScope
{
    private sealed class Samples
    {
        public ConcurrentBag<int> LogWriteMs { get; } = [];
        public ConcurrentBag<int> SendMs { get; } = [];
    }

    private static readonly AsyncLocal<Samples?> current = new();

    /// <summary>
    /// Starts a new batch. Disposing restores the enclosing one, so nesting is safe.
    /// </summary>
    public static Scope Begin() => new();

    /// <summary>
    /// Records one call-log write, measured from <paramref name="startTimestamp"/>. No-op when no
    /// scope is open.
    /// </summary>
    public static void RecordLogWrite(long startTimestamp)
    {
        if (current.Value is { } samples)
            samples.LogWriteMs.Add(ElapsedMs(startTimestamp));
    }

    /// <summary>
    /// Records one completed send, measured from <paramref name="startTimestamp"/>. No-op when no scope
    /// is open.
    /// </summary>
    /// <remarks>
    /// Only a send that returned is sampled: a send that threw never reaches the call site, which is
    /// intended. The question this answers is what a WORKING call spent, and a refused or failed call's
    /// near-zero send time would drag every percentile toward zero.
    /// </remarks>
    public static void RecordSend(long startTimestamp)
    {
        if (current.Value is { } samples)
            samples.SendMs.Add(ElapsedMs(startTimestamp));
    }

    private static int ElapsedMs(long startTimestamp) =>
        (int)Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;

    /// <summary>One batch's timings. Disposing restores the enclosing scope.</summary>
    public sealed class Scope : IDisposable
    {
        private readonly Samples samples = new();
        private readonly Samples? previous;

        internal Scope()
        {
            previous = current.Value;
            current.Value = samples;
        }

        /// <summary>How many calls wrote a request log inside this batch.</summary>
        public int CallCount => samples.LogWriteMs.Count;

        /// <summary>e.g. <c>n=7939 p50=2ms p95=9ms max=118ms</c>, or <c>n=0</c>.</summary>
        public string LogWriteSummary => Summarise(samples.LogWriteMs);

        /// <inheritdoc cref="LogWriteSummary"/>
        public string SendSummary => Summarise(samples.SendMs);

        public void Dispose() => current.Value = previous;

        private static string Summarise(ConcurrentBag<int> values)
        {
            if (values.IsEmpty)
                return "n=0";

            var ordered = values.ToArray();
            Array.Sort(ordered);

            return $"n={ordered.Length} p50={Percentile(ordered, 0.50)}ms p95={Percentile(ordered, 0.95)}ms max={ordered[^1]}ms";
        }

        // Nearest-rank on a sorted array: the smallest sample at or above the quantile. Clamped because
        // Ceiling(q * n) - 1 is -1 for a single sample at a quantile below 1/n.
        private static int Percentile(int[] sorted, double quantile) =>
            sorted[Math.Clamp((int)Math.Ceiling(quantile * sorted.Length) - 1, 0, sorted.Length - 1)];
    }
}
