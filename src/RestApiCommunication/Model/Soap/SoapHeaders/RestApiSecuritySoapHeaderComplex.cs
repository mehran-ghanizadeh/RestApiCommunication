
namespace RestApiCommunication.Model.Soap.SoapHeaders;

public class RestApiSecuritySoapHeaderComplex : RestApiSecuritySoapHeaderSimple, IRestApiSoapHeader
{
    public DateTime Created { get; private set; } = DateTime.UtcNow;

    private const string passwordDigest = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-username-token-profile-1.0#PasswordDigest";
    private const string base64Binary = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-soap-message-security-1.0#Base64Binary";

    private (string createdDate, string nonce, string hashedPassword) GetSecurityElements()
    {
        var encoding = Encoding.UTF8;
        var createdDate = Created.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");

        var Generator = RandomNumberGenerator.Create();
        var _nonce = new byte[16];
        Generator.GetBytes(_nonce);
        var nonce = Convert.ToBase64String(_nonce);

        using var shaPwd1 = SHA1.Create();
        var pwd = shaPwd1.ComputeHash(encoding.GetBytes(Password));
        var nonceBytes = Convert.FromBase64String(nonce);
        var createdBytes = encoding.GetBytes(createdDate);
        var operand = new byte[nonceBytes.Length + createdBytes.Length + pwd.Length];
        Array.Copy(nonceBytes, operand, nonceBytes.Length);
        Array.Copy(createdBytes, 0, operand, nonceBytes.Length, createdBytes.Length);
        Array.Copy(pwd, 0, operand, nonceBytes.Length + createdBytes.Length, pwd.Length);
        var hashedPassword = Convert.ToBase64String(shaPwd1.ComputeHash(operand));

        return (createdDate, nonce, hashedPassword);
    }

    public override XElement SerializeToXElement()
    {
        var elements = GetSecurityElements();
        return new XElement(xmlns + "Security",
                    new XElement(wsse + "UsernameToken",
                        new XAttribute(wsu + "Id", $"SecurityToken-{Guid.NewGuid()}"),
                        new XAttribute(XNamespace.Xmlns + "wsse", wsse.NamespaceName),
                        new XAttribute(XNamespace.Xmlns + "wsu", wsu.NamespaceName),
                        new XElement(wsse + "Username", Username),
                        new XElement(wsse + "Password",
                            new XAttribute("Type", passwordDigest),
                             elements.hashedPassword),
                        new XElement(wsse + "Nonce",
                            new XAttribute("EncodingType", base64Binary),
                            elements.nonce),
                        new XElement(wsu + "Created", elements.createdDate)
                    )
                );
    }
}

