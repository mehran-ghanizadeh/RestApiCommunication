#nullable enable

using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace RestApiCommunication.Model.Authentication;

public class RestApiNetworkCredentialAuthentication(string userName, string password, string? domain = null)
    : RestApiAuthentication
{
    private static readonly byte[] PoolKey = RandomNumberGenerator.GetBytes(32);

    public NetworkCredential Credentials { get; } = new(userName, password, domain);

    internal string PoolIdentity => Convert.ToHexString(HMACSHA256.HashData(PoolKey, Encoding.UTF8.GetBytes($"{domain}:{userName}:{password}")));
}
