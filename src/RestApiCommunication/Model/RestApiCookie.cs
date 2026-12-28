
namespace RestApiCommunication.Model;
public class RestApiCookie(string name, string value)
{
    public string Name { get; set; } = name;
    public string Value { get; set; } = value;
    public string Path { get; set; }
    public string Domain { get; set; }
    public DateTime Expires { get; set; }
    public bool Expired { get; set; }
    public bool HttpOnly { get; set; }
    public bool Secure { get; set; }
    public bool Discard { get; set; }
    public string Comment { get; set; }
    public string Port { get; set; }

    public Cookie ToInternalHttpCookie() 
        => new(this.Name, this.Value)
 {
     Domain = this.Domain,
     Path = this.Path,
     Expires = this.Expires,
     HttpOnly = this.HttpOnly,
     Secure = this.Secure,
     Comment = this.Comment,
     Discard = this.Discard,
     Expired = this.Expired,
     Port = this.Port
 };

    public string ToCookieHeaderValue()
    {
        var parts = new List<string> { $"{Name}={Value}" };

        if (!string.IsNullOrEmpty(Path))
            parts.Add($"Path={Path}");

        if (!string.IsNullOrEmpty(Domain))
            parts.Add($"Domain={Domain}");

        if (Expires != default)
            parts.Add($"Expires={Expires:R}");

        if (Secure)
            parts.Add("Secure");

        if (HttpOnly)
            parts.Add("HttpOnly");

        if (!string.IsNullOrEmpty(Comment))
            parts.Add($"Comment={Comment}");

        if (!string.IsNullOrEmpty(Port))
            parts.Add($"Port={Port}");

        if (Discard)
            parts.Add("Discard");

        return string.Join("; ", parts);
    }

    public static RestApiCookie Parse(string setCookieHeader)
    {
        if (string.IsNullOrWhiteSpace(setCookieHeader))
            return null;

        // TrimEntries does what the old .Select(p => p.Trim()) did, without the intermediate string per
        // attribute; the attribute split below is index-based for the same reason — Split(['='], 2)
        // allocated a string[] plus two substrings on every attribute of every Set-Cookie header, to
        // read a key that is then only compared against a fixed set.
        var parts = setCookieHeader.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parts.Length == 0)
            throw new FormatException("Invalid Set-Cookie header format.");

        var firstSeparator = parts[0].IndexOf('=');
        if (firstSeparator < 0)
            throw new FormatException("Invalid Set-Cookie name-value pair.");

        var cookie = new RestApiCookie(parts[0][..firstSeparator], parts[0][(firstSeparator + 1)..]);

        for (var i = 1; i < parts.Length; i++)
        {
            var part = parts[i];
            var separator = part.IndexOf('=');

            // Still lowercased into a string: the switch arms are case-insensitive by intent (RFC 6265
            // attribute names are, and servers do send "Path"/"HttpOnly"), and a switch over a
            // ReadOnlySpan<char> matches constant strings ORDINALLY — case-sensitively. Slicing rather
            // than splitting is what removes the allocations; lowercasing has to stay.
            var key = (separator < 0 ? part : part[..separator]).TrimEnd().ToLowerInvariant();
            var value = separator < 0 ? null : part[(separator + 1)..].Trim();

            switch (key)
            {
                case "path":
                    cookie.Path = value;
                    break;
                case "domain":
                    cookie.Domain = value;
                    break;
                case "expires":
                    if (DateTime.TryParse(value, out var expires))
                        cookie.Expires = expires;
                    break;
                case "secure":
                    cookie.Secure = true;
                    break;
                case "httponly":
                    cookie.HttpOnly = true;
                    break;
                case "discard":
                    cookie.Discard = true;
                    break;
                case "comment":
                    cookie.Comment = value;
                    break;
                case "port":
                    cookie.Port = value;
                    break;
                    // You can handle SameSite or Max-Age if needed
            }
        }

        // Mark as expired if Expires is in the past
        cookie.Expired = cookie.Expires != default && cookie.Expires <= DateTime.UtcNow;

        return cookie;
    }

}