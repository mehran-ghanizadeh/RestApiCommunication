namespace RestApiCommunication.Serializing.Serializers;
internal static class QueryStringCustomSerializer
{
    internal static string Serialize<T>(T obj, IRestApiTransmitOptions transmitOptions)
    {
        if (obj is ISerializable serializable)
            return serializable.Serialize();

        var sb = new StringBuilder(256);
        obj.AppendQueryString(sb);
        return sb.ToString();
    }

    /// <summary>
    /// Appends <paramref name="obj"/> to <paramref name="sb"/> in query-string form.
    /// <para>
    /// Replaces a per-level <c>List&lt;string&gt;</c> of interpolated pairs that was joined at the end:
    /// every pair was a throwaway string and the join copied them all a second time. The separator
    /// bookkeeping is deliberately faithful to that join rather than tidied — an element that renders
    /// nothing (a nested object whose properties are all null) still consumes a separator, so a value
    /// that used to serialize with a doubled <c>&amp;&amp;</c> still does. Remote services that sign or hash
    /// the query string see byte-identical output.
    /// </para>
    /// </summary>
    private static void AppendQueryString(this object obj, StringBuilder sb, string objectName = null, string indexFormat = null)
    {
        // Counts elements at THIS nesting level only, mirroring the list that used to be joined here.
        // A nested call keeps its own counter, so its first element is not prefixed — the parent has
        // already written the separator that introduces the nested element as a whole.
        var elements = 0;
        var tt = obj.GetType();
        var tempIndex = 0;

        if (!tt.IsPrimitive && tt != typeof(string))
        {
            if (obj is IDictionary dictionary)
            {
                foreach (DictionaryEntry entry in dictionary)
                {
                    if (entry.Value != default)
                    {
                        AppendSeparator(sb, ref elements);
                        sb.Append(entry.Key).Append('=').Append(UrlCodec.UrlEncode(entry.Value));
                    }
                }
            }
            else if (obj is ExpandoObject expando)
            {
                foreach (var entry in (IDictionary<string, object>)expando)
                {
                    if (entry.Value != default)
                    {
                        AppendSeparator(sb, ref elements);
                        sb.Append(entry.Key).Append('=').Append(UrlCodec.UrlEncode(entry.Value));
                    }
                }
            }
            else
            {
                // GetCachedQueryProperties skips [JsonIgnore] members and resolves each key via [JsonProperty]; the
                // per-object null check stays here since it depends on the instance, not the type.
                foreach (var (p, name, nameOnly) in ReflectionCache.GetCachedQueryProperties(tt))
                {
                    var value = p.GetValue(obj, null);
                    if (value is null)
                        continue;

                    if (nameOnly)
                    {
                        // [RestApiQueryStringNameOnly]: emit the bare key (e.g. &DiscountCode), no =value.
                        AppendSeparator(sb, ref elements);
                        sb.Append(name);
                    }
                    else if (value is ICollection enumerable)
                    {
                        foreach (var enumerableItem in enumerable)
                        {
                            var itemType = enumerableItem.GetType();
                            if (itemType.IsGenericType && itemType.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
                            {
                                var (keyProperty, valueProperty) = ReflectionCache.GetCachedKeyValuePairAccessors(itemType);

                                var k = keyProperty.GetValue(enumerableItem);
                                var v = valueProperty.GetValue(enumerableItem);

                                AppendSeparator(sb, ref elements);
                                sb.Append(k).Append('=');
                                AppendValue(sb, v);
                                continue;
                            }
                            var index = !string.IsNullOrEmpty(indexFormat) ? string.Format(indexFormat, tempIndex) : null;

                            // The whole nested render counted as one element of the old list, however
                            // many pairs — or none — it produced.
                            AppendSeparator(sb, ref elements);
                            enumerableItem.AppendQueryString(sb, $"{name}{index}", indexFormat);
                            tempIndex++;
                        }
                    }
                    else
                    {
                        if (p.PropertyType == typeof(ExpandoObject) || p.PropertyType == typeof(object))
                        {
                            ///var propertyValues = (IDictionary<string, object>)value;
                            ///propertyValues.Dump();
                            //result.Add(propertyValues.GetQueryString(indexFormat));
                            AppendSeparator(sb, ref elements);
                            sb.Append("xxx=not-supported");
                        }
                        else
                        {
                            AppendSeparator(sb, ref elements);
                            sb.Append(name).Append('=');
                            AppendValue(sb, value);
                        }
                        //var index = !string.IsNullOrEmpty(indexFormat) ? string.Format(indexFormat, tempIndex) : null;
                    }
                }
            }
        }
        else
        {
            AppendSeparator(sb, ref elements);
            sb.Append(objectName).Append('=');
            AppendValue(sb, obj);
        }
    }

    /// <summary>
    /// Appends a single query-string value, rendering <see cref="bool"/> in lowercase.
    /// <para>
    /// <c>StringBuilder.Append(object)</c> defers to <c>bool.ToString()</c>, which is hardcoded to
    /// <see cref="bool.TrueString"/> — the literal <c>"True"</c> — and is not culture- or casing-configurable.
    /// Remote services whose endpoints compare the raw token (rather than using a case-insensitive parse) read
    /// <c>Credit=True</c> as *not* true, so the flag silently inverts on the wire. Lowercase is the form every
    /// stack accepts, so it is emitted unconditionally.
    /// </para>
    /// <para>
    /// This is the one deliberate departure from the byte-for-byte fidelity the method above preserves: the
    /// interpolation this serializer replaced also produced <c>"True"</c>. No remote service depends on the old
    /// casing — at the time of the change <c>ReqOrderTicket</c> was the only query-string request
    /// model in the solution carrying a <see cref="bool"/> property at all.
    /// </para>
    /// </summary>
    private static void AppendValue(StringBuilder sb, object value)
    {
        if (value is bool flag)
            sb.Append(flag ? "true" : "false");
        else
            sb.Append(value);
    }

    private static void AppendSeparator(StringBuilder sb, ref int elements)
    {
        if (elements++ > 0)
            sb.Append('&');
    }
}
