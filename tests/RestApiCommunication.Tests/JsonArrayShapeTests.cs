using System.Collections.Generic;
using Newtonsoft.Json;
using RestApiCommunication.Enums;
using RestApiCommunication.Exceptions;
using RestApiCommunication.Model.TransmitOptions;
using RestApiCommunication.Serializing;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// Covers what <c>JsonArrayUsingStream</c> does with a body that is valid JSON but is not an array.
/// </summary>
/// <remarks>
/// The reader walked tokens looking for <c>StartObject</c>, so a root OBJECT — a vendor's
/// <c>{"error":"..."}</c> answer — matched on its first token and was deserialized into the element type.
/// The application's JSON contract sets <c>MissingMemberHandling.Ignore</c>
/// (<c>JsonExtensions.JsonSettings</c>), so nothing threw: the caller received a one-element list whose
/// single element had every field at its default. A root SCALAR was the mirror image — no
/// <c>StartObject</c> ever matched, so the caller received an empty list and read it as "the vendor has no
/// items".
/// <para>
/// Neither is something the <c>LooksLikeJson</c> guard could have caught, because both ARE JSON. This is
/// the shape of the payload being wrong, not its syntax, and the deserializer named
/// <c>JsonArrayUsingStream</c> is the one place that can tell.
/// </para>
/// <para>
/// Unlike the unparseable-body policy, this reports by DEFAULT: a readable body of the wrong shape has no
/// legacy contract to preserve and no exception cost to avoid, and the only member using this
/// deserializer belongs to a remote service whose vendor answers with arrays.
/// </para>
/// </remarks>
public class JsonArrayShapeTests
{
    static JsonArrayShapeTests() => RestApiJsonSettings.Use(new JsonSerializerSettings());

    private sealed class Item
    {
        public string code { get; set; }
    }

    private static RestApiTransmitOptions ArrayOptions() => new(null)
    {
        Deserializer = RestApiSerializerType.JsonArrayUsingStream,
        ThrowErrorOnDeserializationError = true
    };

    [Fact]
    public void An_array_body_deserializes_every_element()
    {
        var list = RestApiSerializeHelper.Deserialize<List<Item>>(
            ArrayOptions(), """[{"code":"A"},{"code":"B"}]""");

        Assert.Equal(2, list.Count);
        Assert.Equal("A", list[0].code);
        Assert.Equal("B", list[1].code);
    }

    [Fact]
    public void An_empty_array_is_a_real_answer_of_no_items() 
        => Assert.Empty(RestApiSerializeHelper.Deserialize<List<Item>>(ArrayOptions(), "[]"));

    [Fact]
    public void A_root_object_is_reported_rather_than_read_as_one_blank_element() 
        => Assert.Throws<RestApiDeserializationException<List<Item>>>(
            () => RestApiSerializeHelper.Deserialize<List<Item>>(ArrayOptions(), """{"error":"no availability"}"""));
    [Fact]
    public void A_root_scalar_is_reported_rather_than_read_as_no_items() 
        => Assert.Throws<RestApiDeserializationException<List<Item>>>(
            () => RestApiSerializeHelper.Deserialize<List<Item>>(ArrayOptions(), "\"unexpected\""));
    [Fact]
    public void A_json_null_body_stays_an_empty_list() 
        => Assert.Empty(RestApiSerializeHelper.Deserialize<List<Item>>(ArrayOptions(), "null"));

    [Fact]
    public void The_reported_shape_error_carries_a_reason_free_of_the_body()
    {
        var ex = Assert.Throws<RestApiDeserializationException<List<Item>>>(
            () => RestApiSerializeHelper.Deserialize<List<Item>>(ArrayOptions(), """{"secret":"do-not-log"}"""));

        Assert.NotNull(ex.InnerException);
        Assert.DoesNotContain("do-not-log", ex.InnerException.Message, System.StringComparison.Ordinal);
    }
}
