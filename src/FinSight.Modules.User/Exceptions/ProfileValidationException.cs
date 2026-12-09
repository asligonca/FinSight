namespace FinSight.Modules.User.Exceptions;

public sealed class ProfileValidationException(IReadOnlyDictionary<string, List<string>> errors) : Exception("Profil doğrulaması başarısız")
{
    public IReadOnlyDictionary<string, List<string>> Errors { get; } = errors;
}
