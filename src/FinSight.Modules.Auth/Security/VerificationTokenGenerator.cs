using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace FinSight.Modules.Auth.Security;

// Ders 44: Ham token mailde gider, DB'de sadece SHA-256 hash'i durur.
// DB'ye ve saate dokunmaz -> saf, kolay test edilir.
public sealed class VerificationTokenGenerator : IVerificationTokenGenerator
{
    private const int TokenBytes = 32; // 256 bit

    public string Generate() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));

    public string Hash(string rawToken)
    {
        // Java: Objects.requireNonNull(rawToken, "rawToken zorunlu")
        if (rawToken is null)
        {
            throw new ArgumentNullException(nameof(rawToken), "rawToken zorunlu");
        }
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
    }
}
