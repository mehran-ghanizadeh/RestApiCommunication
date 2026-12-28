namespace RestApiCommunication.Attributes;

/// <summary>
/// Marks a property that, when serialized into a query string, is emitted as its <b>name only</b> — i.e. <c>
/// &amp;DiscountCode</c> rather than <c>&amp;DiscountCode=</c> — for endpoints that expect a bare/flag parameter with
/// no <c>=value</c>. The emitted key still honours <c>[JsonProperty(PropertyName)]</c>. Consumed by <c>
/// QueryStringCustomSerializer</c>. (Property is still subject to the serializer's null skip, so a null value omits it
/// entirely.)
/// </summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class RestApiQueryStringNameOnlyAttribute : Attribute { }
