namespace FinSight.Modules.Auth.Security;

public interface IVerificationTokenGenerator
{
    string Generate();

    string Hash(string rawToken);
}
