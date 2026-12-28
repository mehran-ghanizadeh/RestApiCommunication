using System;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RestApiCommunication.Client;
using RestApiCommunication.Enums;
using RestApiCommunication.Exceptions;
using RestApiCommunication.Model.TransmitOptions;
using RestApiCommunication.Serializing;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Covers the distinction between "no result" and "an answer arrived that could not be parsed".
/// <para>
/// Both used to be the same value. <c>RestApiJsonSettings.LooksLikeJson</c> is consulted before
/// Newtonsoft is handed anything, so a body that is not JSON at all — a proxy's HTML error page, a
/// gateway's 502 — deserialized to <c>default</c> without raising, which silently bypassed
/// <c>ThrowErrorOnDeserializationError</c>. The caller then held a <c>null</c> that meant either "the
/// vendor has nothing for you" or "the vendor answered and we did not understand it", with no way to
/// tell which. On a read path the first reading is harmless; on a money path the second one means the
/// request was delivered and the outcome is unknown, and every remote service that cared had to hand-roll a
/// null guard to say so.
/// </para>
/// <para>
/// The fact is now recorded on the operation's <see cref="RestApiTransmissionScope"/> and, under
/// policy, raised as the deserialization failure it always was. <b>The policy is off by default</b>:
/// every existing caller keeps receiving <c>default</c>, because turning it on for read paths would
/// convert a silent empty result into a thrown exception.
/// </para>
/// </summary>
public class UnparseableResponseTests
{
    /// <summary>
    /// <c>RestApiJsonSettings.Default</c> throws until something supplies the application's JSON
    /// contract, which in production is every wrapper's static constructor.
    /// </summary>
    /// <remarks>
    /// Assign-only and never restored, deliberately. This is a process-wide static, and a class that
    /// installs one in its constructor and restores it in <c>Dispose</c> races every other class doing
    /// the same — xUnit runs different collections in parallel, so there is no collection attribute
    /// that would serialize against a class that has not been written yet. Assigning once from a static
    /// constructor, with settings no assertion depends on, leaves no window to collide in. A test that
    /// ever needs to observe the unconfigured state must not live in this assembly.
    /// </remarks>
    static UnparseableResponseTests() => RestApiJsonSettings.Use(new JsonSerializerSettings());

    private sealed class Reply
    {
        public string status { get; set; }
    }

    private const string ProxyErrorPage =
        "<html><head><title>502 Bad Gateway</title></head><body>gateway-secret-detail</body></html>";

    private static RestApiTransmitOptions Options(bool throwOnDeserializationError = true)
        => new(null)
        {
            Deserializer = RestApiSerializerType.Json,
            ThrowErrorOnDeserializationError = throwOnDeserializationError
        };

    [Fact]
    public void A_body_that_is_not_json_is_recorded_on_the_operation_scope()
    {
        using var scope = RestApiTransmissionScope.Begin();

        RestApiSerializeHelper.Deserialize<Reply>(Options(), ProxyErrorPage);

        // The whole point of item 4: the fact survives the call, so the caller no longer has to infer
        // it from a null. Recording is unconditional -- it costs an increment and changes no behaviour.
        Assert.True(scope.AnyUnparseableResponse);
        Assert.True(RestApiTransmissionScope.AnyUnparseableResponseInCurrentOperation);
    }

    [Fact]
    public void A_body_that_is_not_json_still_answers_default_by_default()
    {
        using var _ = RestApiTransmissionScope.Begin();

        var reply = RestApiSerializeHelper.Deserialize<Reply>(Options(), ProxyErrorPage);

        // Today's behaviour, pinned. ~12 flight clients and several internal wrappers read a 5xx
        // error page as "no result" on their read paths; flipping that by default would turn a silent
        // empty search into a thrown exception.
        Assert.Null(reply);
    }

    [Fact]
    public void An_operation_that_opts_in_covers_every_call_inside_it()
    {
        // This is the arm the base client layer's BookAsync/OrderTicketAsync use. A remote service's client builds its
        // own transmit options per call, so the base envelope cannot reach them -- opting in at the
        // scope is what lets one line cover a whole money-path operation with no remote service edit.
        using var _ = RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true);

        Assert.Throws<RestApiDeserializationException<Reply>>(
            () => RestApiSerializeHelper.Deserialize<Reply>(Options(), ProxyErrorPage));
    }

    [Fact]
    public void An_explicit_refusal_to_throw_on_deserialization_still_wins()
    {
        // Some cache and peer-service clients set this to get nulls rather than
        // exceptions, and neither is on a money path. An explicit "never throw here" is a decision, not
        // an oversight, so the operation-wide policy does not override it.
        using var _ = RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true);

        var reply = RestApiSerializeHelper.Deserialize<Reply>(
            Options(throwOnDeserializationError: false), ProxyErrorPage);

        Assert.Null(reply);
    }

    [Fact]
    public void The_raised_failure_carries_a_reason_that_is_free_of_the_response_body()
    {
        using var _ = RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true);

        var ex = Assert.Throws<RestApiDeserializationException<Reply>>(
            () => RestApiSerializeHelper.Deserialize<Reply>(Options(), ProxyErrorPage));

        // the base client layer.SummariseFailureText walks past our own wrappers and takes the FIRST
        // foreign exception's message, then persists it to ErrorDetails -> CustomAirMessage and
        // the remote service error-history row. A vendor body reaching that column is how a session token or a
        // passenger document number ends up in an admin datatable, so the inner reason must describe
        // the shape of the answer and never quote it.
        Assert.NotNull(ex.InnerException);
        Assert.IsNotType<RestApiException>(ex.InnerException, exactMatch: false);
        Assert.DoesNotContain("gateway-secret-detail", ex.InnerException.Message, StringComparison.Ordinal);
        Assert.Contains("not JSON", ex.InnerException.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_json_null_literal_is_a_real_answer_and_not_an_unparseable_one()
    {
        using var scope = RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true);

        var reply = RestApiSerializeHelper.Deserialize<Reply>(Options(), "null");

        // LooksLikeJson accepts the null literal, so this parses to null legitimately. Treating it as
        // unparseable would report Pending for a vendor that answered "nothing here" plainly.
        Assert.Null(reply);
        Assert.False(scope.AnyUnparseableResponse);
    }

    [Fact]
    public void A_blank_body_is_not_an_unparseable_answer()
    {
        using var scope = RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true);

        var reply = RestApiSerializeHelper.Deserialize<Reply>(Options(), "   ");

        // An empty response has its own exception (RestApiEmptyResponseException) raised in
        // RestApiClient under ThrowErrorOnEmptyResponse, before the serializer is reached. Claiming
        // "the vendor answered and we did not understand it" about a body that carries nothing would
        // be a second, wrong story about the same failure.
        Assert.Null(reply);
        Assert.False(scope.AnyUnparseableResponse);
    }

    [Fact]
    public void A_parseable_body_records_nothing_and_throws_nothing()
    {
        using var scope = RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true);

        var reply = RestApiSerializeHelper.Deserialize<Reply>(Options(), """{"status":"ok"}""");

        Assert.Equal("ok", reply.status);
        Assert.False(scope.AnyUnparseableResponse);
    }

    [Fact]
    public void Recording_outside_a_scope_is_a_no_op()
    {
        // Every deserialization in the solution runs this path; only Book and OrderTicket open a scope.
        // Outside one there must be no throw and nothing to attribute to the next scope opened.
        var reply = RestApiSerializeHelper.Deserialize<Reply>(Options(), ProxyErrorPage);
        Assert.Null(reply);

        using var scope = RestApiTransmissionScope.Begin();
        Assert.False(scope.AnyUnparseableResponse);
    }

    [Fact]
    public void An_unparseable_answer_below_an_async_boundary_reaches_the_frame_that_opened_the_scope()
    {
        // The property the design rests on, and the one an AsyncLocal of a value type would lose: a
        // remote service core awaits its vendor calls, so the deserializer runs on a continuation and never
        // on the frame that reads the fact.
        Task.WhenAll(
            Task.Run(async () =>
            {
                await Task.Yield();
                RestApiSerializeHelper.Deserialize<Reply>(Options(), ProxyErrorPage);
            })).GetAwaiter().GetResult();

        using var scope = RestApiTransmissionScope.Begin();
        Assert.False(scope.AnyUnparseableResponse);
    }

    [Fact]
    public async Task The_fact_recorded_inside_an_operation_is_visible_to_the_frame_that_opened_it()
    {
        using var scope = RestApiTransmissionScope.Begin();

        await Task.Run(async () =>
        {
            await Task.Yield();
            RestApiSerializeHelper.Deserialize<Reply>(Options(), ProxyErrorPage);
        });

        Assert.True(scope.AnyUnparseableResponse);
    }

    [Fact]
    public void Nesting_restores_the_enclosing_operation_and_its_policy()
    {
        using var outer = RestApiTransmissionScope.Begin();

        using (var inner = RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true))
        {
            Assert.Throws<RestApiDeserializationException<Reply>>(
                () => RestApiSerializeHelper.Deserialize<Reply>(Options(), ProxyErrorPage));
            Assert.True(inner.AnyUnparseableResponse);
        }

        // The inner operation's policy left with it, and its answer did not become the outer one's.
        Assert.Null(RestApiSerializeHelper.Deserialize<Reply>(Options(), ProxyErrorPage));
        Assert.True(outer.AnyUnparseableResponse);
    }

    [Fact]
    public void A_graphql_body_that_is_not_json_is_treated_the_same_way()
    {
        using var scope = RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true);

        var options = Options();
        options.Deserializer = RestApiSerializerType.GraphQL;

        // The GraphQL serializer carries its own copy of the LooksLikeJson short-circuit, added after a
        // NullReferenceException on exactly this body shape. One funnel, one answer.
        Assert.Throws<RestApiDeserializationException<Reply>>(
            () => RestApiSerializeHelper.Deserialize<Reply>(options, ProxyErrorPage));
        Assert.True(scope.AnyUnparseableResponse);
    }
}
