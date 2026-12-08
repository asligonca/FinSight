namespace FinSight.Modules.Auth.Events;

// Aynı "doğrulama maili" olayı iki farklı mail üretir: hoş geldin + doğrula, ya da yeni adresi doğrula
public enum VerificationPurpose
{
    REGISTRATION,
    EMAIL_CHANGE,
}
