namespace FinSight.Modules.Auth.Exceptions;

// Google ID token geçersiz: sahte imza, süresi dolmuş, başka uygulamanın token'ı... Sebep dışarı verilmez
public sealed class GoogleTokenInvalidException() : Exception("Google ID token geçersiz");
