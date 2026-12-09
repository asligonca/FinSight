namespace FinSight.Modules.Auth.Security;

public interface IPasswordHasher
{
    string Hash(string rawPassword);

    bool Verify(string rawPassword, string? hash);
}
