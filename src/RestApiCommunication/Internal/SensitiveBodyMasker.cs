using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text;

namespace RestApiCommunication.Internal;

/// <summary>
/// Masks sensitive VALUES inside a logged request/response BODY (JSON, XML/SOAP, form-urlencoded,
/// query string) — the body-shaped counterpart to <see cref="SensitiveHttpKeyMasker"/>, which judges
/// header NAMES.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this is a third term list and not a reuse of <see cref="SensitiveHttpKeyMasker"/>'s:</b>
/// that list matches by raw case-insensitive SUBSTRING and contains the short fragment
/// <c>"pass"</c>. That is correct for an HTTP header name — a header is named after exactly what it
/// holds — and catastrophic for a body in a travel CRS, where <c>passenger</c>, <c>passengers</c>,
/// <c>passport</c> and <c>PassengerName</c> occur thousands of times in a single search response.
/// Reusing it would both destroy the logs and defeat the prefilter below (every body would hit).
/// The mechanism used instead is <c>Common.SqlParameterMasker</c>'s: normalize the key, then match
/// FULL, SPECIFIC, UNAMBIGUOUS terms. The argument for why that rule is right — and why word
/// tokenization is not — rests on matching full, specific terms rather than short fragments.
/// Three key shapes (HTTP header name, SQL parameter name, body field name) with three different
/// collision profiles is why three lists exist.
/// </para>
/// <para>
/// <b>Why not Regex and not a parser:</b> Regex over a megabyte body is several passes plus match
/// allocations; parse-and-reserialize costs tens of milliseconds, puts megabyte strings on the LOH,
/// and destroys the "these are the exact bytes we sent" property that makes the log worth keeping.
/// The prefilter below is one vectorized pass and returns the input instance untouched when there is
/// nothing to mask, which is the overwhelmingly common case.
/// </para>
/// </remarks>
public static class SensitiveBodyMasker
{
    /// <summary>
    /// What every masked value is replaced by, for every writer. Public because the width is a
    /// SECURITY property, not a formatting one: three different widths (<c>***</c> / <c>*****</c> /
    /// <c>*******</c>) used to leak the length of what was hidden, and collapsing them to one is only
    /// durable if the three writers read the same constant instead of each spelling it.
    /// </summary>
    public const string MaskToken = "***";

    /// <summary>
    /// Stands in for a payload the masker could not scan. Public for the same reason as
    /// <see cref="MaskToken"/>: every writer that guards a <see cref="Mask"/> call must emit the SAME
    /// marker, or a reader cannot tell "withheld" from "absent" without knowing which writer produced
    /// the file. Deliberately self-describing for that reason.
    /// </summary>
    public const string MaskFailedPlaceholder = "<body omitted: sensitive-value masking failed>";

    // Full, specific, unambiguous terms only — never a short fragment ("pass", "card", "api") that is
    // also a substring of a benign word. Mirrors Common.SqlParameterMasker's list, plus "session" and
    // "cookie" (a login response carries its token under one of those names).
    // Single-word terms. IsSensitiveKey normalizes a candidate key (strips every keySeparators
    // character, lowercases) before matching, so only the separator-free form is ever compared.
    //
    // "officepass" is here as its own full term for the reason the rule above exists: one remote service takes the
    // office credential in the QUERY STRING (.../Penalty.jsp?...&OfficeUser=OFFICE.WS&OfficePass=111111)
    // and in the /AirFare/FareQuote JSON body, and
    // "officepass" contains none of the terms beside it - so the prefilter never hit and the password
    // reached a file served by /Developer/Log in clear. It CANNOT be closed by adding the fragment
    // "pass": this repo emits boardingPass, boardingPassNumber, bypassAdvancePurchase, liftPass,
    // flightPass and activePassengerCount on the wire, and masking those guts the logs the fix is meant
    // to keep readable. One vendor spelling, listed once, is the in-doctrine answer.
    private static readonly string[] singleWordTerms =
        { "password", "passwd", "pwd", "passport", "token", "secret", "authorization",
          "cvv", "session", "cookie", "officepass", "melicode" };

    // Terms written as two words in the wild, split at the seam a separator may occupy. Splitting them
    // HERE rather than listing "cardnumber" beside {card,number} is what keeps the two representations
    // from drifting: sensitiveTerms concatenates these, BuildPrefilterTerms crosses them with every
    // keySeparators character, and a term added here reaches both. Listing it in only one place is the
    // shape that let {"card.number":"4111111111111111"} through — one term, two lists, one updated.
    //
    // A tuple rather than a string[][]: both readers below need exactly two parts, and a pair type says
    // so where `parts[0]`/`parts[1]` only asserts it at each use site.
    private static readonly (string First, string Second)[] compoundTermParts =
        { ("api", "key"), ("card", "number"), ("credit", "card") };

    // The canonical, separator-free terms: the single words plus each compound's concatenation.
    // DECLARATION ORDER IS LOAD-BEARING — see prefilterTerms below.
    private static readonly string[] sensitiveTerms = BuildSensitiveTerms();

    private static string[] BuildSensitiveTerms()
    {
        var terms = new List<string>(singleWordTerms);

        foreach (var (first, second) in compoundTermParts)
            terms.Add(first + second);

        return terms.ToArray();
    }

    // Attribute names too SHORT to live in sensitiveTerms, matched EXACTLY and only where the key carries
    // the SHAPE of an XML attribute (see IsSensitiveAttributeKey). One SOAP API writes the account
    // password as a one-letter attribute — <iden u="…" p="{Password}" … agtpwd="{AdvancedPassword}"/>,
    // in its transaction SOAP header — so "agtpwd" masked while "p" beside it did not,
    // which reads as MORE sanitised than it is. A bare "p" cannot go in sensitiveTerms: that list is
    // substring-matched against every key shape and would mask most of a payload.
    //
    // "pw" is SPECULATIVE and is recorded as such: no remote service in this repo emits a pw= attribute
    // (grepped, zero hits). It stays because the asymmetry runs one way — the shape check confines it
    // to `pw="…"` in attribute position, where a false hit costs one scan that finds nothing, while a
    // miss is a credential on disk. Dropping it for want of a current caller is the same reasoning
    // that left that one-letter p unmasked beside a correctly masked agtpwd for two rounds.
    private static readonly string[] sensitiveAttributeNames = { "p", "pw" };

    // Exactly the characters IsSensitiveKey strips before matching. The two must agree: a separator
    // the normalizer removes but the prefilter cannot spell is a spelling that normalizes to a
    // sensitive key and is never reached — which is how '.' was missed, leaving
    // {"card.number":"4111111111111111"} written to the log in clear.
    private const string keySeparators = "-_.";

    // What the prefilter searches for in RAW body text, where separators are still present. This must
    // be a SUPERSET of sensitiveTerms: the prefilter is the outer gate, and anything it fails to find
    // can never be masked, no matter what the key check would have decided. The compound terms above
    // are concatenations, so each needs one spelling per separator listed explicitly — "api_key" does
    // not contain "apikey". Same reasoning as SensitiveHttpKeyMasker.sensitiveKeys.
    //
    // DECLARATION ORDER IS LOAD-BEARING: static field initializers run top to bottom, so every array
    // BuildPrefilterTerms reads must be declared above this line or it reads null and the type
    // initializer throws — on the logging path, where the masker is first touched.
    private static readonly string[] prefilterTerms = BuildPrefilterTerms();

    /// <summary>
    /// Builds the prefilter list, DERIVING the separator spellings from <see cref="keySeparators"/> and
    /// the short-attribute literals from <see cref="sensitiveAttributeNames"/>, rather than repeating
    /// either by hand.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The hand-written version listed <c>p="</c> / <c>p='</c> and silently omitted <c>pw</c>, so an
    /// entry in <see cref="sensitiveAttributeNames"/> named a shape the gate in front of it could never
    /// see — the exact failure this class's own invariant warns about, reintroduced one level down.
    /// Generating them makes that drift impossible: adding a name to that array widens the gate with it.
    /// </para>
    /// <para>
    /// The separator spellings were hand-written too, and drifted the same way: they listed <c>-</c> and
    /// <c>_</c> while <see cref="IsSensitiveKey"/> also strips <c>.</c>, so <c>card.number</c> normalized
    /// to a sensitive key that no literal could ever surface — a full card number in clear in a file
    /// served by <c>/Developer/Log</c>. Crossing <see cref="compoundTermParts"/> with the same
    /// <see cref="keySeparators"/> the normalizer strips makes the superset invariant structural: adding
    /// a separator to one side widens the other with it.
    /// </para>
    /// <para>
    /// The literals include the <c>=</c> and the quote rather than the bare name, so they still hit any
    /// attribute whose name ENDS in one ( <c>group="</c>, <c>map="</c> ). That is accepted — a false
    /// prefilter hit costs one scan that finds nothing, a miss is a silent leak.
    /// </para>
    /// <para>
    /// <b>Known limit — absolute, not conditional:</b> these literals admit no whitespace around
    /// <c>=</c>, so a short attribute written <c>p = "secret"</c> is NEVER masked. It does not help for
    /// something else in the body to trip the prefilter: <c>MaskCore</c> re-anchors on
    /// <c>IndexOfAny(candidates)</c> for every hit rather than walking each token, so a key that no
    /// literal can start inside is never expanded and never judged. The <c>SkipWhitespace</c> tolerance
    /// in <see cref="IsSensitiveAttributeKey"/> is therefore unreachable for exactly the names that
    /// method exists to judge — it does real work only for the long names, which arrive through their
    /// own term in <see cref="sensitiveTerms"/>. Accepted because no remote service here emits the spaced form
    /// (the known <c>p="…"</c> attributes are written tight) and enumerating every whitespace permutation would multiply
    /// the literal list for a shape that does not occur; recorded because an earlier version of this
    /// remark claimed the conditional coverage above, which was wrong.
    /// </para>
    /// </remarks>
    private static string[] BuildPrefilterTerms()
    {
        var terms = new List<string>(sensitiveTerms);

        foreach (var (first, second) in compoundTermParts)
            foreach (var separator in keySeparators)
                terms.Add(first + separator + second);

        foreach (var name in sensitiveAttributeNames)
        {
            terms.Add(name + "=\"");
            terms.Add(name + "='");
        }

        return terms.ToArray();
    }

    private static readonly SearchValues<string> candidates =
        SearchValues.Create(prefilterTerms, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Returns <paramref name="body"/> with sensitive values replaced by <c>***</c>, or the SAME
    /// INSTANCE when nothing matched. Callers may rely on that reference equality.
    /// </summary>
    public static string Mask(string body)
    {
        if (string.IsNullOrEmpty(body))
            return body;

        // One vectorized multi-term pass. -1 is the hot path.
        if (body.AsSpan().IndexOfAny(candidates) < 0)
            return body;

        return MaskCore(body);
    }

    private static string MaskCore(string body)
    {
        StringBuilder sb = null;
        var pos = 0;

        while (pos < body.Length)
        {
            var rel = body.AsSpan(pos).IndexOfAny(candidates);
            if (rel < 0)
                break;

            var hit = pos + rel;
            var keyStart = ExpandLeft(body, hit);
            var keyEnd = ExpandRight(body, hit);       // exclusive

            if ((IsSensitiveKey(body, keyStart, keyEnd) || IsSensitiveAttributeKey(body, keyStart, keyEnd)) &&
                TryFindValue(body, keyStart, keyEnd, out var valueStart, out var valueEnd))
            {
                // First confirmed match — only now is a copy worth paying for. Everything scanned so
                // far was passed over unchanged, so catch the builder up before appending this one.
                if (sb is null)
                {
                    sb = new StringBuilder(body.Length);
                    sb.Append(body, 0, pos);
                }

                sb.Append(body, pos, valueStart - pos).Append(MaskToken);
                pos = valueEnd;
                continue;
            }

            // Not a key, or no value shape after it. Advancing to keyEnd (not hit + 1) avoids
            // rescanning the same token once per term that matches it.
            //
            // The Max looks unreachable and is — every prefilter term begins with a letter, so
            // ExpandRight always advances at least one position and keyEnd > hit. It is kept because
            // it is a LOOP-PROGRESS guard, not a dead branch: a future term beginning with a character
            // IsKeyChar rejects would give keyEnd == hit, and without the Max this loop would spin
            // forever on the logging path. One comparison per non-match is the right price for that.
            var advance = Math.Max(keyEnd, hit + 1);
            sb?.Append(body, pos, advance - pos);
            pos = advance;
        }

        if (sb is null)
            return body;   // the prefilter hit, but nothing was a real key — no allocation, no copy

        sb.Append(body, pos, body.Length - pos);
        return sb.ToString();
    }

    private static bool IsKeyChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '-' or ':' or '.';

    private static int ExpandLeft(string s, int i)
    {
        while (i > 0 && IsKeyChar(s[i - 1])) i--;
        return i;
    }

    private static int ExpandRight(string s, int i)
    {
        while (i < s.Length && IsKeyChar(s[i])) i++;
        return i;
    }

    /// <summary>
    /// Normalize (drop every <see cref="keySeparators"/> character, lowercase) then full-term match,
    /// colon segment by colon segment.
    /// </summary>
    private static bool IsSensitiveKey(string s, int start, int end)
    {
        // A ':' can separate an XML namespace prefix from a local name ("soap:Password") or sit inside
        // a compound key ("Token:Value"). Testing each segment as it closes catches the sensitive term
        // on EITHER side; the earlier "reset and keep only the last segment" rule silently missed the
        // second shape, which is a false negative in a security control.
        var length = end - start;
        Span<char> buffer = length <= 64 ? stackalloc char[64] : new char[length];
        var n = 0;

        for (var i = start; i < end; i++)
        {
            var c = s[i];
            // Read from the same constant the prefilter spells its separator variants from, so the
            // two can never disagree about what a separator is.
            if (keySeparators.Contains(c)) continue;
            if (c == ':')
            {
                if (ContainsSensitiveTerm(buffer[..n])) return true;
                n = 0;
                continue;
            }

            buffer[n++] = char.ToLowerInvariant(c);
        }

        return ContainsSensitiveTerm(buffer[..n]);
    }

    /// <summary>
    /// True when the key is one of the short <see cref="sensitiveAttributeNames"/> and carries the SHAPE
    /// of an XML attribute: preceded by whitespace, followed by <c>=</c> and a quote.
    /// </summary>
    /// <remarks>
    /// The shape check is what confines this widened rule to what motivated it — a bare <c>p</c> is a
    /// plausible field name in other syntaxes, and masking every JSON <c>"p": …</c> would gut unrelated
    /// diagnostics. The preceding-whitespace requirement is what rejects the JSON case (a key there is
    /// preceded by <c>"</c>) and an element name (preceded by <c>&lt;</c>).
    /// <para>
    /// What it deliberately does NOT check is whether the shape sits inside a real open tag. That check
    /// existed and was removed.
    /// </para>
    /// </remarks>
    private static bool IsSensitiveAttributeKey(string s, int start, int end)
    {
        var key = s.AsSpan(start, end - start);

        foreach (var name in sensitiveAttributeNames)
            if (key.Equals(name.AsSpan(), StringComparison.OrdinalIgnoreCase))
                return TryReadAttributeQuote(s, start, end, out _, out _);

        return false;
    }

    /// <summary>
    /// The attribute SHAPE test, in one place: a key preceded by whitespace and followed by <c>=</c>
    /// and an opening quote. Reports that quote and the index just past it — the value's first
    /// character.
    /// </summary>
    /// <remarks>
    /// <see cref="IsSensitiveAttributeKey"/> and <see cref="TryFindXmlAttributeValue"/> both need
    /// exactly these four steps, and since the tag-position gate was deleted they need nothing else —
    /// the two copies had become the same test written twice, which is two places for the definition
    /// of "attribute-shaped" to drift apart. One of the two is a security gate and the other decides
    /// how much text the mask covers, so a drift between them is not a cosmetic problem.
    /// </remarks>
    private static bool TryReadAttributeQuote(string s, int keyStart, int keyEnd, out char quote, out int valueStart)
    {
        quote = '\0';
        valueStart = 0;

        if (keyStart == 0 || !char.IsWhiteSpace(s[keyStart - 1]))
            return false;

        var i = SkipWhitespace(s, keyEnd);
        if (i >= s.Length || s[i] != '=')
            return false;

        i = SkipWhitespace(s, i + 1);
        if (i >= s.Length || s[i] is not ('"' or '\''))
            return false;

        quote = s[i];
        valueStart = i + 1;
        return true;
    }

    private static bool ContainsSensitiveTerm(ReadOnlySpan<char> normalized)
    {
        foreach (var term in sensitiveTerms)
            if (normalized.IndexOf(term.AsSpan(), StringComparison.Ordinal) >= 0)
                return true;

        return false;
    }

    private static bool TryFindValue(string s, int keyStart, int keyEnd, out int valueStart, out int valueEnd)
        => TryFindJsonValue(s, keyStart, keyEnd, out valueStart, out valueEnd)
        || TryFindXmlValue(s, keyStart, keyEnd, out valueStart, out valueEnd)
        || TryFindXmlNameValuePairValue(s, keyStart, keyEnd, out valueStart, out valueEnd)
        || TryFindXmlAttributeValue(s, keyStart, keyEnd, out valueStart, out valueEnd)
        || TryFindFormValue(s, keyStart, keyEnd, out valueStart, out valueEnd)
        || TryFindMultipartFormValue(s, keyStart, keyEnd, out valueStart, out valueEnd);

    /// <summary>
    /// multipart/form-data: the key is the value of a Content-Disposition <c>name=</c> parameter, quoted
    /// or bare — <c>form-data; name="password"</c> or <c>form-data; name=password</c> — and the part's value is
    /// the text between the blank line that ends its headers and the next boundary line.
    /// </summary>
    /// <remarks>
    /// An OAuth token request (password grant username/password, refresh-token grant
    /// refresh_token) is sent as <c>multipart/form-data</c>, a shape the other four arms cannot see:
    /// the key sits inside a quoted attribute VALUE, not JSON's <c>"key":</c>, an XML element/attribute,
    /// or a form <c>key=value</c> pair delimited by <c>&amp;</c>. Without this arm the part's raw value
    /// — a password or refresh token — reached the remote service log in clear.
    /// <para>
    /// The precondition (<c>s[keyStart-1] == '"'</c> and <c>s[keyEnd] == '"'</c>, PLUS the literal
    /// <c>name=</c> immediately before the opening quote) is what keeps this from firing on a bare
    /// occurrence of a sensitive term as a VALUE elsewhere in the body — e.g. the <c>grant_type</c>
    /// part's own value is the literal text <c>password</c>, but it is not quoted at all (it sits alone
    /// on its own line), so the quote check fails before the <c>name=</c> check is ever reached.
    /// </para>
    /// <para>
    /// On a truncated capture (no blank line, or no closing boundary found) this over-masks — to the
    /// end of the body — rather than skipping, the same direction every other arm in this class takes:
    /// a truncated credential in clear is worse than a diagnostic line lost.
    /// </para>
    /// </remarks>
    private static bool TryFindMultipartFormValue(string s, int keyStart, int keyEnd, out int valueStart, out int valueEnd)
    {
        valueStart = valueEnd = 0;

        if (keyStart == 0 || keyEnd >= s.Length)
            return false;

        // Quoted (RFC 7578: name="password") or bare (name=password, then the end of the header line or
        // the next parameter) — and the bare form is the one that matters: .NET's MultipartFormDataContent
        // writes it, so such a token request goes out as `name=password` and the quoted-only check let
        // the password through in clear. Either way `name=` must sit immediately before the key, which is
        // what still keeps the grant_type part's own VALUE (`password`, alone on its line) out.
        var quoted = s[keyStart - 1] == '"' && s[keyEnd] == '"';
        var bare = !quoted && s[keyEnd] is '\r' or '\n' or ';';
        if (!quoted && !bare)
            return false;

        const string namePrefix = "name=";
        var prefixStart = keyStart - (quoted ? 1 : 0) - namePrefix.Length;
        if (prefixStart < 0 ||
            !s.AsSpan(prefixStart, namePrefix.Length).Equals(namePrefix.AsSpan(), StringComparison.OrdinalIgnoreCase))
            return false;

        // The part's value follows the blank line that ends its headers. Tolerates a bare LF as well
        // as CRLF — MultipartFormDataContent writes CRLF, but a captured/re-wrapped body is not worth
        // a missed credential over.
        var headerEnd = s.IndexOf("\r\n\r\n", keyEnd, StringComparison.Ordinal);
        var headerEndLength = 4;
        if (headerEnd < 0)
        {
            headerEnd = s.IndexOf("\n\n", keyEnd, StringComparison.Ordinal);
            headerEndLength = 2;
        }

        if (headerEnd < 0)
            return false;

        valueStart = headerEnd + headerEndLength;

        var boundary = s.IndexOf("\r\n--", valueStart, StringComparison.Ordinal);
        if (boundary < 0)
            boundary = s.IndexOf("\n--", valueStart, StringComparison.Ordinal);

        valueEnd = boundary < 0 ? s.Length : boundary;
        return valueEnd > valueStart;
    }

    /// <summary>
    /// XML/SOAP attribute: the key is preceded by whitespace and followed by <c>=</c> and a quote.
    /// </summary>
    /// <remarks>
    /// Element-shaped credentials are handled by <see cref="TryFindXmlValue"/>; this arm exists because
    /// several remote services carry them as ATTRIBUTES instead, where the key is preceded by whitespace and
    /// so matches none of the other three rules. The OTA contracts declare exactly that shape
    /// (<c>MessagePassword</c> as an <c>XmlAttribute</c> in some SOAP models), and one SOAP API
    /// writes <c>&lt;iden u="…" p="…" agtpwd="…"/&gt;</c>
    /// — where <c>agtpwd</c> is caught by the "pwd" term and the one-letter <c>p</c> only by
    /// <see cref="sensitiveAttributeNames"/>. Without this arm the key was recognised as sensitive and
    /// then written out unmasked, which is a silent miss rather than a visible failure.
    /// <para>
    /// The failure path below OVER-masks rather than skips, matching what
    /// <see cref="TryFindXmlValue"/> documents: an unterminated quote masks to the next <c>&lt;</c>
    /// (illegal unescaped inside an attribute value, so it is the earliest point the value can
    /// honestly be said to end). Skipping would leave the credential in clear, which is the one
    /// outcome worth avoiding.
    /// </para>
    /// <para>
    /// <b>The closing quote alone is not a bound.</b> It is the next same-quote character anywhere
    /// later in the body, which on prose may be the OPENING quote of a real credential attribute
    /// further down — the mask then eats that attribute's key and the value lands in clear on the far
    /// side of it. An over-mask that swallows a later key is not a safer direction, it is the unsafe
    /// one wearing the safe one's clothes. So EVERY closed-quote path asks one question before it
    /// accepts <c>close</c>: does the span about to be masked contain a sensitive key? See
    /// <see cref="WouldSwallowASensitiveKey"/> — the question is asked with the same
    /// <see cref="candidates"/> gate that decides sensitivity everywhere else in this class, not with
    /// a second predicate over markup. Three review rounds each answered it in one branch, or with a
    /// hand-rolled shape test that saw only ATTRIBUTE keys, and each moved the hole rather than
    /// closing it.
    /// </para>
    /// <para>
    /// <b>The shape is the whole rule — there is no tag-position check.</b> There was one, and ten
    /// consecutive review rounds each found one more input on which it answered wrongly; it is gone.
    /// The cost is that attribute-shaped PROSE in a text node now masks
    /// ( <c>&lt;Note&gt;the setting is password="changeme"&lt;/Note&gt;</c> ), which is over-masking —
    /// the direction this class resolves every other ambiguity towards. That cost is NOT bounded to
    /// one balanced <c>name="value"</c> pair: an unbalanced quote in prose masks on to the next
    /// <c>&lt;</c>, so a whole clause of a text node can go.
    /// </para>
    /// <para>
    /// The key question above carries one residual in the opposite direction, recorded because it is
    /// the only place this arm masks LESS than the closing quote would: a value that merely CONTAINS a
    /// sensitive word AND a space ( <c>agtpwd="my password 1"</c> ) trips
    /// <see cref="WouldSwallowASensitiveKey"/> and truncates at that space, leaving the tail in clear.
    /// Accepted over the alternative, which is a later credential's key eaten whole; a value with no
    /// whitespace ( the shape a credential actually has ) still masks to <c>close</c>, because the
    /// whitespace fallback then finds nothing before it.
    /// </para>
    /// </remarks>
    private static bool TryFindXmlAttributeValue(string s, int keyStart, int keyEnd, out int valueStart, out int valueEnd)
    {
        valueEnd = 0;

        if (!TryReadAttributeQuote(s, keyStart, keyEnd, out var quote, out valueStart))
            return false;

        // An unescaped '<' cannot appear inside an attribute value, so where there is one it is the
        // earliest point the value can honestly be said to end.
        var nextTag = s.IndexOf('<', valueStart);

        var close = s.IndexOf(quote, valueStart);
        if (close < 0)
        {
            // Truncated capture: the value never closes. Mask to the next '<' — the first position the
            // value provably ended — or to the end of the text when there is none.
            valueEnd = nextTag < 0 ? s.Length : nextTag;

            // ...but only a MARKUP body gets to claim everything to that point. Deleting the
            // tag-position gate made this path reachable from ordinary prose, where a stray quote
            // after a sensitive word swallowed the rest of the body — an error line reading
            // `invalid token=" — remote service returned 500, correlation abc123` masked from the quote to
            // the end, taking the diagnostic with it. A real XML attribute is always preceded by the
            // '<' of its own tag, so requiring one cannot reject a genuine attribute; without one,
            // fall back to the HTML5 rule for an unquoted value and stop at the first whitespace.
            // That still masks a truncated non-markup credential ( apikey="abc at end of body )
            // rather than skipping it, which is the direction that matters.
            if (s.AsSpan(0, keyStart).IndexOf('<') < 0)
            {
                var i2 = valueStart;
                while (i2 < valueEnd && !char.IsWhiteSpace(s[i2])) i2++;
                valueEnd = i2;
            }
        }
        else if (!WouldSwallowASensitiveKey(s, valueStart, close))
        {
            // The ordinary case: nothing between the quotes could be a key, so the closing quote ends
            // the value — whatever else is in there. `<iden agtpwd="a<b<c"/>` masks WHOLE, which is the
            // point: an unescaped '<' inside the span makes the input malformed, but malformed is not
            // a reason to leave two thirds of a credential on disk.
            valueEnd = close;
        }
        else
        {
            // Extending to `close` would cover a later sensitive KEY, and the two outcomes are not
            // symmetric. Masking over extra VALUE text over-masks, which this class resolves ambiguity
            // towards; masking over the key in FRONT of a value strands that value — MaskCore resumes
            // past it with nothing left to recognise it by, and it is written in clear:
            //
            //   <r><Note>set token=" here</Note><iden agtpwd="s3cr3t"/></r>
            //     masking to `close` eats `agtpwd=` itself and s3cr3t is emitted verbatim.
            //
            // So stop early instead. The '<' of a following tag is the honest bound where there is
            // one; where there is not — the span is prose, or not markup at all — fall back to the
            // HTML5 unquoted-value rule the truncated branch already uses and stop at the first
            // whitespace, never past `close`.
            if (nextTag >= 0 && nextTag < close)
            {
                valueEnd = nextTag;
            }
            else
            {
                var i = valueStart;
                while (i < close && !char.IsWhiteSpace(s[i])) i++;
                valueEnd = i;
            }
        }

        return valueEnd > valueStart;                  // agtpwd="" has nothing to mask
    }

    /// <summary>
    /// True when masking all of <c>[from, to)</c> would cover a key this class would otherwise have
    /// masked a value for.
    /// </summary>
    /// <remarks>
    /// Asked with <see cref="candidates"/> — the same prefilter that gates sensitivity everywhere else
    /// — rather than a predicate written for this decision. That is deliberate and is the whole content
    /// of the fix: three consecutive review rounds expressed this question as a NEW test over markup
    /// (does the span contain a tag? an attribute assignment?), and each version recognised one key
    /// shape and was blind to the other three. <c>IndexOfAny(candidates)</c> sees the attribute,
    /// element, JSON and form spellings alike, because it is the very gate that decides which of them
    /// get masked — a key it cannot see is a key nothing downstream would have masked either, so
    /// swallowing it costs nothing.
    /// <para>
    /// Errs towards "yes", and the cost of that is bounded: a false positive (a value that merely
    /// CONTAINS a sensitive word — <c>agtpwd="my password"</c>) truncates one mask at the first
    /// whitespace inside its own value. A false negative is a whole later credential in clear.
    /// </para>
    /// </remarks>
    private static bool WouldSwallowASensitiveKey(string s, int from, int to) =>
        s.AsSpan(from, to - from).IndexOfAny(candidates) >= 0;

    /// <summary>JSON: the key must be quoted and followed by ':'. That is what keeps prose from matching.</summary>
    /// <remarks>
    /// Three value shapes, not two. A sensitive key may hold a STRUCTURE — <c>{"session":{…}}</c>,
    /// <c>{"token":["t1","t2"]}</c> — and a structure is neither a quoted string nor a bare literal, so
    /// it must be recognised before the literal scan or it falls into it: that scan stops at the first
    /// <c>,</c> / <c>}</c> / <c>]</c> / whitespace INSIDE the structure, reports success, and the whole
    /// remainder — credential included — is written verbatim. On a pretty-printed body, which remote service
    /// captures routinely are, the scan stopped at the newline one character in and only the <c>{</c>
    /// was masked.
    /// </remarks>
    private static bool TryFindJsonValue(string s, int keyStart, int keyEnd, out int valueStart, out int valueEnd)
    {
        valueStart = valueEnd = 0;

        if (keyStart == 0 || s[keyStart - 1] != '"' || keyEnd >= s.Length || s[keyEnd] != '"')
            return false;

        var i = SkipWhitespace(s, keyEnd + 1);
        if (i >= s.Length || s[i] != ':')
            return false;

        i = SkipWhitespace(s, i + 1);
        if (i >= s.Length)
            return false;

        if (s[i] == '"')
        {
            valueStart = i + 1;
            var j = valueStart;
            while (j < s.Length)
            {
                if (s[j] == '\\') { j += 2; continue; }
                if (s[j] == '"') break;
                j++;
            }

            if (j >= s.Length)
            {
                // Truncated capture: the value never closes. Skipping here would leave the credential
                // entirely in clear, and NO later arm can recover it — the element arm needs a '<'
                // before the key, the attribute arm needs whitespace, the form arm needs a delimiter,
                // and the character before a JSON key is always '"'. So over-mask instead, the same
                // answer TryFindXmlAttributeValue gives on the identical failure. A raw control
                // character cannot appear unescaped inside a JSON string, so it is the earliest point
                // the value can honestly be said to end.
                var end = valueStart;
                while (end < s.Length && !char.IsControl(s[end])) end++;
                valueEnd = end;
                return valueEnd > valueStart;
            }

            valueEnd = j;
            return true;
        }

        if (s[i] is '{' or '[')
        {
            // A structured value is masked as ONE value, brackets included. See the remarks above for
            // what falling through to the literal scan costs.
            valueStart = i;
            var balanced = IndexOfBalancedEnd(s, i);
            valueEnd = balanced < 0 ? s.Length : balanced + 1;   // unterminated — over-mask, as above
            return valueEnd > valueStart;
        }

        // Literal: number, true/false/null.
        valueStart = i;
        var k = i;
        while (k < s.Length && s[k] is not (',' or '}' or ']') && !char.IsWhiteSpace(s[k])) k++;
        valueEnd = k;
        return valueEnd > valueStart;
    }

    /// <summary>
    /// Index of the brace or bracket that closes the structure opening at <paramref name="start"/>, or
    /// -1 when it never closes.
    /// </summary>
    /// <remarks>
    /// String-aware, because a <c>{</c> or <c>]</c> inside a string value is not structure — and
    /// nesting-aware, because the FIRST close brace in <c>{"a":{"b":1}}</c> is not the one that ends it.
    /// Deliberately tolerant of a mismatched pair ( <c>{…]</c> ): one depth counter over both bracket
    /// kinds keeps the scan total on malformed input, which is the input this class exists for, at the
    /// cost of ending a mask one construct early or late on a body that was never valid JSON anyway.
    /// </remarks>
    private static int IndexOfBalancedEnd(string s, int start)
    {
        var depth = 0;
        var inString = false;

        for (var i = start; i < s.Length; i++)
        {
            var c = s[i];

            if (inString)
            {
                if (c == '\\') { i++; continue; }
                if (c == '"') inString = false;
                continue;
            }

            switch (c)
            {
                case '"':
                    inString = true;
                    break;

                case '{' or '[':
                    depth++;
                    break;

                case '}' or ']':
                    if (--depth <= 0) return i;
                    break;
            }
        }

        return -1;
    }

    private static int SkipWhitespace(string s, int i)
    {
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        return i;
    }

    /// <summary>XML/SOAP: the key must be an element name — preceded by '&lt;' and followed by '&gt;' or attributes.</summary>
    private static bool TryFindXmlValue(string s, int keyStart, int keyEnd, out int valueStart, out int valueEnd)
    {
        valueStart = valueEnd = 0;

        if (keyStart == 0 || s[keyStart - 1] != '<')
            return false;

        var tagEnd = FindTagEndOrOverMask(s, keyEnd);

        if (tagEnd < 0 || (tagEnd > keyEnd && s[tagEnd - 1] == '/'))
            return false;                               // never closed, or self-closing

        valueStart = tagEnd + 1;

        // A CDATA-wrapped value — <Password><![CDATA[secret]]></Password> — is a common SOAP shape.
        // Mask INSIDE the section so the document stays well formed; masking the whole span would
        // delete the CDATA markers and change how the body parses.
        const string cdataOpen = "<![CDATA[";
        if (valueStart + cdataOpen.Length <= s.Length &&
            s.AsSpan(valueStart, cdataOpen.Length).SequenceEqual(cdataOpen))
        {
            var cdataEnd = s.IndexOf("]]>", valueStart, StringComparison.Ordinal);
            if (cdataEnd < 0) return false;             // unterminated — leave it alone

            valueStart += cdataOpen.Length;
            valueEnd = cdataEnd;
            return valueEnd > valueStart;
        }

        var close = IndexOfClosingTag(s, valueStart, s.AsSpan(keyStart, keyEnd - keyStart));
        if (close < 0) return false;

        valueEnd = close;
        return valueEnd > valueStart;                   // <Password></Password> has nothing to mask
    }

    private const string pairNameOpenTag = "<Name>";
    private const string pairNameCloseTag = "</Name>";
    private const string pairValueElementName = "Value";

    /// <summary>
    /// XML name/value pair: the sensitive term is the whole TEXT of a <c>&lt;Name&gt;</c> element, and
    /// the value it names is the content of the <c>&lt;Value&gt;</c> element straight after it —
    /// <c>&lt;Name&gt;AgentPassword&lt;/Name&gt;&lt;Value&gt;secret&lt;/Value&gt;</c>.
    /// </summary>
    /// <remarks>
    /// Some remote services send their agent credentials this way (<c>CustomParameter</c>), and no other arm can see it. The term is
    /// element TEXT, preceded by <c>&gt;</c>, so the element arm (needs <c>&lt;</c>), the attribute arm
    /// (needs whitespace) and the form arm (needs a delimiter) all decline it. The term was recognised
    /// as sensitive and then the password was written out in clear.
    /// <para>
    /// The text of <c>&lt;Name&gt;</c> must be the term alone, so prose there
    /// (<c>&lt;Name&gt;reset your password&lt;/Name&gt;</c>) does not mask its neighbour. Once the
    /// <c>&lt;Value&gt;</c> open tag is found, <see cref="TryFindXmlValue"/> reads the value, so CDATA,
    /// nesting, <c>&lt;Value/&gt;</c> and the over-mask rules are the element arm's, not a second copy.
    /// </para>
    /// </remarks>
    private static bool TryFindXmlNameValuePairValue(string s, int keyStart, int keyEnd, out int valueStart, out int valueEnd)
    {
        valueStart = valueEnd = 0;

        var beforeKey = SkipWhitespaceBackward(s, keyStart);
        if (beforeKey < pairNameOpenTag.Length ||
            !s.AsSpan(beforeKey - pairNameOpenTag.Length, pairNameOpenTag.Length).Equals(pairNameOpenTag.AsSpan(), StringComparison.OrdinalIgnoreCase))
            return false;

        var i = SkipWhitespace(s, keyEnd);
        if (i + pairNameCloseTag.Length > s.Length ||
            !s.AsSpan(i, pairNameCloseTag.Length).Equals(pairNameCloseTag.AsSpan(), StringComparison.OrdinalIgnoreCase))
            return false;

        i = SkipWhitespace(s, i + pairNameCloseTag.Length);
        if (i >= s.Length || s[i] != '<')
            return false;

        // The name must END here — "Value" must not match the prefix of "ValueType".
        var valueNameStart = i + 1;
        var valueNameEnd = valueNameStart + pairValueElementName.Length;
        if (valueNameEnd > s.Length ||
            !s.AsSpan(valueNameStart, pairValueElementName.Length).Equals(pairValueElementName.AsSpan(), StringComparison.OrdinalIgnoreCase) ||
            (valueNameEnd < s.Length && IsKeyChar(s[valueNameEnd])))
            return false;

        return TryFindXmlValue(s, valueNameStart, valueNameEnd, out valueStart, out valueEnd);
    }

    private static int SkipWhitespaceBackward(string s, int i)
    {
        while (i > 0 && char.IsWhiteSpace(s[i - 1])) i--;
        return i;
    }

    /// <summary>
    /// <see cref="FindTagEnd"/> quote-aware, retried quote-blind when that finds no end at all.
    /// </summary>
    /// <remarks>
    /// An attribute value may legally contain <c>&gt;</c> ( <c>type="a&gt;b"</c> ), so the scan tracks
    /// quotes. But an UNBALANCED quote would then run to end-of-string and skip masking altogether — a
    /// silent miss on exactly the malformed input this control exists for — so the retry ignores quotes
    /// and over-masks instead. Over-masking is the safe direction; skipping is not.
    /// <para>
    /// Both callers need that pair. Spelled out at each site it read as two independent decisions, and
    /// a fix applied to one copy would have quietly dropped the fallback from the other.
    /// </para>
    /// </remarks>
    private static int FindTagEndOrOverMask(string s, int from)
    {
        var end = FindTagEnd(s, from, respectQuotes: true);
        return end >= 0 ? end : FindTagEnd(s, from, respectQuotes: false);
    }

    /// <summary>Index of the '&gt;' ending an open tag whose name ended at <paramref name="from"/>, or -1.</summary>
    private static int FindTagEnd(string s, int from, bool respectQuotes)
    {
        var quote = '\0';

        for (var i = from; i < s.Length; i++)
        {
            var c = s[i];

            if (respectQuotes && quote != '\0')
            {
                if (c == quote) quote = '\0';
                continue;
            }

            if (respectQuotes && c is '"' or '\'') { quote = c; continue; }
            if (c == '>') return i;
            if (c == '<') return -1;                    // malformed — bail rather than guess
        }

        return -1;
    }

    /// <summary>
    /// Index of the "&lt;/name&gt;" that BALANCES the element whose content starts at
    /// <paramref name="from"/>, or -1. Depth is counted so a same-named child cannot steal the match:
    /// in <c>&lt;Token&gt;&lt;Token&gt;a&lt;/Token&gt;SECRET&lt;/Token&gt;</c> the inner close must not
    /// terminate the outer element, or SECRET is emitted in the clear.
    /// </summary>
    private static int IndexOfClosingTag(string s, int from, ReadOnlySpan<char> name)
    {
        var depth = 0;
        var i = from;

        while (i < s.Length)
        {
            var lt = s.IndexOf('<', i);
            if (lt < 0) return -1;

            var isClose = lt + 1 < s.Length && s[lt + 1] == '/';
            var nameAt = isClose ? lt + 2 : lt + 1;

            if (!IsTagNamed(s, nameAt, name, out var afterName))
            {
                i = lt + 1;
                continue;
            }

            if (isClose)
            {
                var j = afterName;
                while (j < s.Length && char.IsWhiteSpace(s[j])) j++;

                if (j < s.Length && s[j] == '>')
                {
                    if (depth == 0) return lt;
                    depth--;
                    i = j + 1;
                    continue;
                }

                i = lt + 1;
                continue;
            }

            // A same-named element opens here. A self-closing one needs no matching close tag.
            var end = FindTagEndOrOverMask(s, afterName);
            if (end < 0) return -1;

            if (!(end > afterName && s[end - 1] == '/'))
                depth++;

            i = end + 1;
        }

        return -1;
    }

    /// <summary>True when the element name starting at <paramref name="at"/> is exactly <paramref name="name"/>.</summary>
    private static bool IsTagNamed(string s, int at, ReadOnlySpan<char> name, out int after)
    {
        after = at + name.Length;

        if (after > s.Length || !s.AsSpan(at, name.Length).SequenceEqual(name))
            return false;

        // The name must END here — "Token" must not match the prefix of "TokenValue".
        return after == s.Length || !IsKeyChar(s[after]);
    }

    /// <summary>
    /// form-urlencoded / query string: the key must start the body or follow a recognized delimiter
    /// (see <see cref="IsFormKeyDelimiter"/>) and be followed by '='.
    /// </summary>
    /// <remarks>
    /// Requiring the delimiter BEFORE the key is what keeps <c>grant_type=password</c> — where
    /// "password" is the VALUE — from being read as a key. The value terminates on any character that
    /// cannot legally appear unencoded in a form value, not merely on '&amp;': a query string embedded
    /// inside a JSON string (<c>{"url":"https://x?apikey=abc"}</c>) would otherwise run the mask past
    /// the closing quote and corrupt the document. Base64 padding ('=', '+', '/') is deliberately NOT
    /// a terminator — it is legal in a value and stopping there would leave part of a token exposed.
    /// </remarks>
    private static bool TryFindFormValue(string s, int keyStart, int keyEnd, out int valueStart, out int valueEnd)
    {
        valueStart = valueEnd = 0;

        if (keyStart != 0 && !IsFormKeyDelimiter(s[keyStart - 1]))
            return false;

        if (keyEnd >= s.Length || s[keyEnd] != '=')
            return false;

        valueStart = keyEnd + 1;

        var i = valueStart;
        while (i < s.Length && !IsFormValueEnd(s[i])) i++;

        valueEnd = i;
        return valueEnd > valueStart;                  // "token=" has nothing to mask
    }

    /// <summary>
    /// Characters that may precede a form/query key. '?' and '&amp;' are the obvious ones; '#' matters
    /// because the OAuth2 implicit grant returns its token in the URL FRAGMENT
    /// (<c>…/cb#access_token=…&amp;token_type=bearer</c>, RFC 6749 §4.2.2) — without it the real
    /// credential is skipped while the harmless <c>token_type</c> beside it gets masked. ';' was a
    /// legal separator in HTML 4 and still appears in cookie-shaped and matrix-parameter payloads.
    /// </summary>
    private static bool IsFormKeyDelimiter(char c) => c is '&' or '?' or '#' or ';';

    /// <summary>
    /// Characters that cannot legally appear unencoded inside a form value, so each ends one.
    /// </summary>
    /// <remarks>
    /// Base64 padding ('=', '+', '/') is deliberately absent — it is legal in a value and stopping
    /// there would leave part of a token exposed. '#' and '\' ARE terminators, which leaves one known
    /// residual: a value carrying a raw, unencoded '#' or '\' has its mask truncated, emitting
    /// <c>apikey=***#123</c> — a mask sitting beside plaintext, which reads as safer than it is.
    /// Accepted because both characters must be percent-encoded per RFC 3986 / RFC 1866, and because
    /// in a URL a '#' far more often marks a genuine fragment boundary — where the text after it is
    /// not part of the value at all, and is now scanned as its own key region.
    /// </remarks>
    private static bool IsFormValueEnd(char c) 
        => IsFormKeyDelimiter(c)
        || c is '"' or '\'' or '<' or '>' or '}' or ']' or '\\'
        || char.IsWhiteSpace(c);
}
