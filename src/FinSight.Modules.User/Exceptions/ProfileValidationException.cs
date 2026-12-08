namespace FinSight.Modules.User.Exceptions;

// PATCH gövdesi Bean Validation ile doğrulanamaz (alanın "gönderilmemesi" ile "null" ayrımı gerekir), bu yüzden elle.
// Hata biçimi doğrulama filtresi hatalarıyla AYNI: alan -> mesajlar
public sealed class ProfileValidationException(IReadOnlyDictionary<string, List<string>> errors) : Exception("Profil doğrulaması başarısız")
{
    public IReadOnlyDictionary<string, List<string>> Errors { get; } = errors;
}
