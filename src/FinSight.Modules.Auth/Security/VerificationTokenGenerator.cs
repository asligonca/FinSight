using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace FinSight.Modules.Auth.Security;

public sealed class VerificationTokenGenerator : IVerificationTokenGenerator
{
    private const int TokenBytes = 32;

    public string Generate() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));

    public string Hash(string rawToken)
    {
        if (rawToken is null)
        {
            throw new ArgumentNullException(nameof(rawToken), "rawToken zorunlu");
        }
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
    }
}
