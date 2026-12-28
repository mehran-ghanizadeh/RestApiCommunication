using System.Buffers;

namespace RestApiCommunication.Extensions;

public static class UrlCodec
{
    // RFC 3986 §2.3 unreserved set. SearchValues turns the membership test into a vectorized lookup
    // and — through IndexOfAnyExcept — lets the encoder copy whole unreserved runs in one Append,
    // replacing a linear scan over a 66-element char[] performed once per input character.
    private static readonly SearchValues<char> UnreservedChars =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_.~");

    private const string HexUpper = "0123456789ABCDEF";

    // One run of consecutive %XX escapes is decoded into a buffer this size before being turned into
    // text; 256 bytes covers any realistic query value. Longer runs rent from the pool instead.
    private const int StackScratchBytes = 256;

    public static string UrlEncode(object value) => value is not null ? UrlEncode(value.ToString()) : string.Empty;

    public static string UrlEncode(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var remaining = value.AsSpan();

        // Nothing to escape — the common case for ids, dates and numbers. Hand back the original
        // instance instead of rebuilding an identical string one character at a time.
        if (remaining.IndexOfAnyExcept(UnreservedChars) < 0)
            return value;

        var sb = new StringBuilder(value.Length + 16);

        // Hoisted out of the loop deliberately: a stackalloc inside a loop body is not reused between
        // iterations, so it would grow the frame once per escaped character.
        Span<byte> utf8 = stackalloc byte[4];

        while (!remaining.IsEmpty)
        {
            var escapeAt = remaining.IndexOfAnyExcept(UnreservedChars);
            if (escapeAt < 0)
            {
                sb.Append(remaining);
                break;
            }

            if (escapeAt > 0)
            {
                sb.Append(remaining[..escapeAt]);
                remaining = remaining[escapeAt..];
            }

            // Encode a whole code point, not a UTF-16 code unit. Encoding.UTF8.GetBytes([c]) could not
            // see a surrogate pair, so an astral character (emoji, rare CJK) came out as the U+FFFD
            // bytes %EF%BF%BD twice rather than its real UTF-8. On malformed input — a lone surrogate,
            // which has no UTF-8 encoding — DecodeFromUtf16 yields U+FFFD and consumes one char, the
            // same substitution the framework encoders make, so the loop always advances.
            Rune.DecodeFromUtf16(remaining, out var rune, out var charsConsumed);

            var byteCount = rune.EncodeToUtf8(utf8);
            for (var i = 0; i < byteCount; i++)
                sb.Append('%').Append(HexUpper[utf8[i] >> 4]).Append(HexUpper[utf8[i] & 0xF]);

            remaining = remaining[charsConsumed..];
        }

        return sb.ToString();
    }

    public static string UrlDecode(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        // No escape sequence at all — nothing to rebuild.
        if (value.IndexOf('%') < 0)
            return value;

        var sb = new StringBuilder(value.Length);

        // A run of consecutive escapes decodes to at most one byte per three input characters. The
        // previous shape grew a List<byte> and copied it out (ToArray) once per run, on top of a
        // Substring allocated for every single %XX.
        byte[] rented = null;
        Span<byte> scratch = stackalloc byte[StackScratchBytes];
        var maxRunBytes = value.Length / 3;
        if (maxRunBytes > StackScratchBytes)
        {
            rented = ArrayPool<byte>.Shared.Rent(maxRunBytes);
            scratch = rented;
        }

        try
        {
            var runLength = 0;
            var i = 0;

            while (i < value.Length)
            {
                if (value[i] == '%' && i + 2 < value.Length &&
                    IsHex(value[i + 1]) && IsHex(value[i + 2]))
                {
                    scratch[runLength++] = (byte)((FromHex(value[i + 1]) << 4) | FromHex(value[i + 2]));
                    i += 3;
                    continue;
                }

                // A run ends at the first character that is not part of an escape: decode everything
                // collected so far as one UTF-8 sequence, so multi-byte characters stay intact.
                if (runLength > 0)
                {
                    sb.Append(Encoding.UTF8.GetString(scratch[..runLength]));
                    runLength = 0;
                }

                sb.Append(value[i]);
                i++;
            }

            if (runLength > 0)
                sb.Append(Encoding.UTF8.GetString(scratch[..runLength]));
        }
        finally
        {
            if (rented is not null)
                ArrayPool<byte>.Shared.Return(rented);
        }

        return sb.ToString();
    }

    private static bool IsHex(char c) =>
        (c >= '0' && c <= '9') ||
        (c >= 'a' && c <= 'f') ||
        (c >= 'A' && c <= 'F');

    // IsHex has already validated the character, so no range check is needed here: ORing 0x20
    // lowercases 'A'..'F' and leaves '0'..'9' alone.
    private static int FromHex(char c) => c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;
}
