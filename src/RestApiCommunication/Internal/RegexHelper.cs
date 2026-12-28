using System;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using RegexAlias = System.Text.RegularExpressions.Regex;

namespace RestApiCommunication.Internal;

public static class RegexHelper
{
    // Thread-safe regex cache keyed by (pattern, options).
    //
    // A TUPLE key, not the concatenation "pattern||options" this used to build. That concatenation
    // allocated twice on EVERY call — once for the flags enum's name via ToString(), once for the
    // joined string — including on the hot paths (RestApiXmlExtensions.SerializeAndSanitize and
    // RestApiXmlWriter.GetXml run per SOAP request), purely to look up an entry already in the
    // dictionary. It was also ambiguous in principle: a pattern containing the separator could
    // collide with a different pattern/options pair. The tuple compares both fields structurally
    // through EqualityComparer<T>.Default, with no allocation and no boxing.
    private static readonly ConcurrentDictionary<(string Pattern, RegexOptions Options), RegexAlias> _cache = new();

    // Default timeout (can be changed globally)
    public static TimeSpan DefaultTimeout { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Equivalent to RegexHelper.IsMatch but with a timeout.
    /// </summary>
    public static bool IsMatch(string input, string pattern, RegexOptions options = RegexOptions.None)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        var regex = GetInstance(pattern, options);

        try
        {
            return regex.IsMatch(input);
        }
        catch (RegexMatchTimeoutException)
        {
            // Handle timeout here — logging, fallback, etc.
            return false;
        }
    }

    /// <remarks>
    /// The factory is <c>static</c> so it is cached in a compiler-generated field instead of a fresh
    /// closure per call. The non-static lambda this replaces captured <c>pattern</c> and
    /// <c>options</c>, so it allocated a display class on every lookup — even on the hit path, where
    /// <see cref="ConcurrentDictionary{TKey,TValue}.GetOrAdd(TKey, Func{TKey, TValue})"/> never
    /// invokes it. Everything the factory needs is in the key.
    /// <para>
    /// For a pattern that is a compile-time constant, prefer <c>[GeneratedRegex]</c> over this cache
    /// entirely — it emits a source-generated matcher with no dictionary lookup and no interpretation.
    /// This helper exists for the patterns that are composed at runtime.
    /// </para>
    /// </remarks>
    public static RegexAlias GetInstance(string pattern, RegexOptions options = RegexOptions.None)
    {
        if (pattern is null) throw new ArgumentNullException(nameof(pattern));

        return _cache.GetOrAdd(
            (pattern, options),
            static key => new RegexAlias(key.Pattern, key.Options, DefaultTimeout));
    }

    public static string Replace(string input, string pattern, string replacement, RegexOptions options = RegexOptions.None)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        var regex = GetInstance(pattern, options);

        return regex.Replace(input, replacement);
    }

    public static string Replace(string input, string pattern, MatchEvaluator matchEvaluator, RegexOptions options = RegexOptions.None)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        var regex = GetInstance(pattern, options);

        return regex.Replace(input, matchEvaluator);
    }

    /// <summary>
    /// Clears cached regexes if needed (optional maintenance)
    /// </summary>
    public static void ClearCache() => _cache.Clear();
}
