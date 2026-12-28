using System;
using System.Diagnostics;
using System.Threading.Tasks;
using RestApiCommunication.Client;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Covers <see cref="RestApiCallTimingScope"/> — the ambient accumulator that lets one fan-out report
/// where its wall-clock went without emitting telemetry per call.
/// <para>
/// Per-call was not an option. <c>CustomMessageInspector.CalculateIOWriteTime</c> is the cautionary
/// case: on 2026-08-18 a single bulk route-fetch made one such per-call line the platform's
/// second-loudest signature at 1,342 events. A fan-out of 7,939 calls would be far worse, so the
/// samples are aggregated in the scope and one line is written per batch.
/// </para>
/// </summary>
public class CallTimingScopeTests
{
    [Fact]
    public void Recording_outside_a_scope_is_a_no_op()
    {
        // Every remote service call in the solution runs these two calls. Outside a Booking fan-out there is
        // no scope: they must not throw, and they must not be attributed to the next scope opened.
        RestApiCallTimingScope.RecordLogWrite(Stopwatch.GetTimestamp());
        RestApiCallTimingScope.RecordSend(Stopwatch.GetTimestamp());

        using var scope = RestApiCallTimingScope.Begin();

        Assert.Equal(0, scope.CallCount);
        Assert.Equal("n=0", scope.SendSummary);
    }

    [Fact]
    public void A_scope_counts_the_calls_recorded_inside_it()
    {
        using var scope = RestApiCallTimingScope.Begin();

        RestApiCallTimingScope.RecordLogWrite(Stopwatch.GetTimestamp());
        RestApiCallTimingScope.RecordLogWrite(Stopwatch.GetTimestamp());
        RestApiCallTimingScope.RecordSend(Stopwatch.GetTimestamp());

        Assert.Equal(2, scope.CallCount);
        Assert.Contains("n=2", scope.LogWriteSummary, StringComparison.Ordinal);
        Assert.Contains("n=1", scope.SendSummary, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_scope_reports_no_samples_rather_than_zeroes()
    {
        // A batch that recorded nothing must say so. Reporting p50=0ms would read as "instant".
        using var scope = RestApiCallTimingScope.Begin();

        Assert.Equal(0, scope.CallCount);
        Assert.Equal("n=0", scope.LogWriteSummary);
        Assert.Equal("n=0", scope.SendSummary);
    }

    [Fact]
    public void The_summary_names_the_percentiles_and_the_maximum()
    {
        using var scope = RestApiCallTimingScope.Begin();

        RestApiCallTimingScope.RecordLogWrite(Stopwatch.GetTimestamp());

        Assert.Contains("p50=", scope.LogWriteSummary, StringComparison.Ordinal);
        Assert.Contains("p95=", scope.LogWriteSummary, StringComparison.Ordinal);
        Assert.Contains("max=", scope.LogWriteSummary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Samples_recorded_below_an_async_boundary_reach_the_frame_that_opened_the_scope()
    {
        // This is the property the whole design rests on, and the one an AsyncLocal<T> of a value type
        // would silently lose: the fan-out's tasks record on thread-pool continuations, never on the
        // frame that reads the summary. RestApiTransmissionScope uses a mutable box for exactly this
        // reason and its own test pins the same thing.
        using var scope = RestApiCallTimingScope.Begin();

        await Task.WhenAll(
            Task.Run(async () => { await Task.Yield(); RestApiCallTimingScope.RecordSend(Stopwatch.GetTimestamp()); }),
            Task.Run(async () => { await Task.Yield(); RestApiCallTimingScope.RecordSend(Stopwatch.GetTimestamp()); }));

        Assert.Contains("n=2", scope.SendSummary, StringComparison.Ordinal);
    }

    [Fact]
    public void Nesting_restores_the_enclosing_scope()
    {
        using var outer = RestApiCallTimingScope.Begin();
        RestApiCallTimingScope.RecordSend(Stopwatch.GetTimestamp());

        using (var inner = RestApiCallTimingScope.Begin())
        {
            RestApiCallTimingScope.RecordSend(Stopwatch.GetTimestamp());
            Assert.Contains("n=1", inner.SendSummary, StringComparison.Ordinal);
        }

        RestApiCallTimingScope.RecordSend(Stopwatch.GetTimestamp());

        // The inner batch's samples belong to the inner batch. Booking opens one scope per fan-out and
        // both run inside the same request, so leakage between them would merge two different phases.
        Assert.Contains("n=2", outer.SendSummary, StringComparison.Ordinal);
    }
}
