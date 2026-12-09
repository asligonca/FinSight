using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using FinSight.Modules.Auth.Dtos;

namespace FinSight.Modules.Auth.Security;

public sealed partial class BCryptPasswordHasher : IPasswordHasher
{
    public const int WorkFactor = 10;

    [GeneratedRegex(@"\A\$2(a|y|b)?\$(\d\d)\$[./0-9A-Za-z]{53}\z", RegexOptions.CultureInvariant)]
    private static partial Regex BCryptHashPattern();

    private readonly string _dummyHash = BCrypt.Net.BCrypt.HashPassword(
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)), BCrypt.Net.BCrypt.GenerateSalt(WorkFactor, 'a'));

    public string Hash(string rawPassword)
    {
        ArgumentNullException.ThrowIfNull(rawPassword);
        if (PasswordRules.Utf8ByteCount(rawPassword) > PasswordRules.MaxUtf8Bytes)
        {
            throw new ArgumentException("Password cannot be more than 72 bytes (UTF-8)", nameof(rawPassword));
        }
        return BCrypt.Net.BCrypt.HashPassword(rawPassword, BCrypt.Net.BCrypt.GenerateSalt(WorkFactor, 'a'));
    }

    public bool Verify(string rawPassword, string? hash)
    {
        ArgumentNullException.ThrowIfNull(rawPassword);

        if (hash is null)
        {
            _ = SafeVerify(rawPassword, _dummyHash);
            return false;
        }
        return SafeVerify(rawPassword, hash);
    }

    private static bool SafeVerify(string rawPassword, string hash)
    {
        if (PasswordRules.Utf8ByteCount(rawPassword) > PasswordRules.MaxUtf8Bytes)
        {
            return false;
        }
        if (!BCryptHashPattern().IsMatch(hash))
        {
            return false;
        }
        try
        {
            return BCrypt.Net.BCrypt.Verify(rawPassword, hash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return false;
        }
    }
}
