using System;
using System.Security.Authentication;
using System.Threading;
using RestApiCommunication.Extensions;
using RestApiCommunication.Utilities;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// The <c>Transmit:</c> line is the only part of a cURL repro that cannot be recovered from the log's
/// own sections, so writer and reader agreeing is what keeps a synthesized cURL faithful. Both live on
/// <see cref="CurlTransmitFacts"/> precisely so they cannot drift; these tests pin that.
/// </summary>
public class CurlTransmitFactsTests
{
    [Fact]
    public void All_defaults_produce_no_line() 
        => Assert.Null(new CurlTransmitFacts().ToLogLine());

    [Theory]
    [InlineData(null, null)]            // no explicit deadline — the 180s fallback is not a fact worth a line
    [InlineData(0, null)]               // TimeSpan.Zero
    [InlineData(500, null)]             // sub-second: would truncate to "--max-time 0", a cURL that fails instantly
    [InlineData(999, null)]             // the boundary below the floor
    [InlineData(1000, 1)]               // the floor itself
    [InlineData(30_000, 30)]
    [InlineData(90_500, 90)]            // truncation is fine once there is a whole second to keep
    public void The_transmit_timeout_has_a_one_second_floor(int? milliseconds, int? expectedSeconds)
    {
        // RestApiRequestExtensions is internal; RestApiCommunication.csproj opens it to this assembly
        // specifically so these boundaries can be pinned — nothing exercised them before.
        var deadline = milliseconds is null ? (TimeSpan?)null : TimeSpan.FromMilliseconds(milliseconds.Value);

        Assert.Equal(expectedSeconds, RestApiRequestExtensions.TransmitTimeoutSeconds(deadline));
    }

    [Fact]
    public void An_infinite_transmit_timeout_emits_nothing() 
        => Assert.Null(RestApiRequestExtensions.TransmitTimeoutSeconds(Timeout.InfiniteTimeSpan));

    [Fact]
    public void A_populated_set_round_trips()
    {
        var facts = new CurlTransmitFacts(
            timeoutSeconds: 300, tls: SslProtocols.Tls12, insecure: true, proxy: true, graphQl: true);

        var line = facts.ToLogLine();
        Assert.Equal("timeout=300; tls=1.2; insecure=1; proxy=1; ser=GraphQL", line);

        Assert.True(CurlTransmitFacts.TryParse(line, out var parsed));
        Assert.Equal(300, parsed.TimeoutSeconds);
        Assert.Equal(SslProtocols.Tls12, parsed.Tls);
        Assert.True(parsed.Insecure);
        Assert.True(parsed.Proxy);
        Assert.True(parsed.GraphQl);
    }

    [Fact]
    public void Tls13_round_trips()
    {
        var line = new CurlTransmitFacts(tls: SslProtocols.Tls13).ToLogLine();
        Assert.Equal("tls=1.3", line);

        Assert.True(CurlTransmitFacts.TryParse(line, out var parsed));
        Assert.Equal(SslProtocols.Tls13, parsed.Tls);
    }

    [Fact]
    public void Only_the_non_default_facts_are_written()
    {
        var facts = new CurlTransmitFacts(timeoutSeconds: 60);
        Assert.Equal("timeout=60", facts.ToLogLine());
    }

    [Fact]
    public void A_partial_line_parses_and_leaves_the_rest_default()
    {
        Assert.True(CurlTransmitFacts.TryParse("insecure=1", out var parsed));
        Assert.Null(parsed.TimeoutSeconds);
        Assert.Equal(SslProtocols.None, parsed.Tls);
        Assert.True(parsed.Insecure);
        Assert.False(parsed.Proxy);
        Assert.False(parsed.GraphQl);
    }

    [Fact]
    public void An_unknown_key_is_ignored_rather_than_fatal()
    {
        // A capture written by a newer build must still render on an older one.
        Assert.True(CurlTransmitFacts.TryParse("timeout=30; futureKey=whatever", out var parsed));
        Assert.Equal(30, parsed.TimeoutSeconds);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not a facts line at all")]
    [InlineData("insecure=0; proxy=0")]
    public void Nothing_meaningful_reports_failure_without_throwing(string line) 
        => Assert.False(CurlTransmitFacts.TryParse(line, out _));

    [Fact]
    public void A_non_numeric_timeout_is_ignored_rather_than_throwing() 
        => Assert.False(CurlTransmitFacts.TryParse("timeout=soon", out _));

    [Fact]
    public void Whitespace_around_separators_is_tolerated()
    {
        Assert.True(CurlTransmitFacts.TryParse("  timeout = 45 ;  insecure = 1  ", out var parsed));
        Assert.Equal(45, parsed.TimeoutSeconds);
        Assert.True(parsed.Insecure);
    }

    [Fact]
    public void The_section_label_is_the_one_the_renderer_looks_for() 
        => Assert.Equal("Transmit:", CurlTransmitFacts.SectionLabel);
}
