namespace FinSight.SharedKernel.Web;

public class AuthenticationRequiredException : Exception
{
    public AuthenticationRequiredException()
        : base("Authentication required")
    {
    }

    public AuthenticationRequiredException(string message)
        : base(message)
    {
    }
}

public sealed class BadCredentialsException : AuthenticationRequiredException
{
    public BadCredentialsException()
        : base("Bad credentials")
    {
    }
}
