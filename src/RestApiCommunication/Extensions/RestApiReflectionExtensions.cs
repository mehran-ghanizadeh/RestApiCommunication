namespace RestApiCommunication.Extensions;
public static partial class RestApiReflectionExtensions
{
    /// <summary>
    /// The type's name with everything that is not an identifier run removed — which is what strips the
    /// arity suffix a generic type's <see cref="Type.Name"/> carries (<c>List`1</c> → <c>List</c>).
    /// </summary>
    /// <remarks>
    /// Cached rather than rewritten. The result is a pure function of the <see cref="Type"/>, but the
    /// regex-plus-LINQ pipeline behind it ran on every SOAP body serialization
    /// (<c>SoapEnvelopeCustomSerializer</c> uses it for both the body tag and each additional element).
    /// A hand-rolled scan would be faster still and is deliberately not taken: this string becomes the
    /// element name a remote service sees on the wire, so equivalence is worth more here than the handful of
    /// instructions, and a cache is provably equivalent where a reimplementation is not.
    /// </remarks>
    public static string GetNormalizedTypeName(this object obj) =>
        ReflectionCache.GetCachedNormalizedTypeName(obj.GetType());

    internal static string NormalizeTypeName(string typeName) =>
        string.Join(string.Empty, TypeNameIdentifierRuns().Matches(typeName).Select(q => q.Value));

    internal static XmlRootAttribute GetXmlRoot(this Type tt) => tt.GetCustomAttribute<XmlRootAttribute>();
    internal static XmlTypeAttribute GetXmlType(this Type tt) => tt.GetCustomAttribute<XmlTypeAttribute>();

    [GeneratedRegex(@"[A-Za-z_][A-Za-z_\d]*")]
    private static partial Regex TypeNameIdentifierRuns();
}

internal static class ReflectionCache
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, PropertyInfo[]> _properties = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, FieldInfo[]> _fields = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, (PropertyInfo Key, PropertyInfo Value)> _keyValuePairAccessors = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, (PropertyInfo Prop, string Name, bool NameOnly)[]> _queryProperties = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, string> _normalizedTypeNames = new();

    public static PropertyInfo[] GetCachedProperties(Type type) =>
        _properties.GetOrAdd(type, static t => t.GetProperties());

    // Properties to emit when serializing a type to a query string: honours Newtonsoft's [JsonIgnore]
    // (property dropped entirely) and [JsonProperty(PropertyName)] (key overridden), falling back to the
    // CLR property name. NameOnly flags a [RestApiQueryStringNameOnly] property, emitted as its name with no
    // =value. Cached per type since the attribute reflection is otherwise repeated on every call.
    public static (PropertyInfo Prop, string Name, bool NameOnly)[] GetCachedQueryProperties(Type type) =>
        _queryProperties.GetOrAdd(type, static t => t.GetProperties()
            .Where(p => p.GetCustomAttribute<JsonIgnoreAttribute>() is null)
            .Select(p =>
            {
                var jsonProperty = p.GetCustomAttribute<JsonPropertyAttribute>();
                var name = !string.IsNullOrEmpty(jsonProperty?.PropertyName) ? jsonProperty.PropertyName : p.Name;
                var nameOnly = p.GetCustomAttribute<RestApiQueryStringNameOnlyAttribute>() is not null;
                return (p, name, nameOnly);
            })
            .ToArray());

    public static FieldInfo[] GetCachedFields(Type type) =>
        _fields.GetOrAdd(type, static t => t.GetFields());

    public static (PropertyInfo Key, PropertyInfo Value) GetCachedKeyValuePairAccessors(Type type) =>
        _keyValuePairAccessors.GetOrAdd(type, static t => (t.GetProperty("Key"), t.GetProperty("Value")));

    public static string GetCachedNormalizedTypeName(Type type) =>
        _normalizedTypeNames.GetOrAdd(type, static t => RestApiReflectionExtensions.NormalizeTypeName(t.Name));
}
