namespace FinSight.Modules.Auth.Exceptions;

// GOOGLE_CLIENT_ID ayarlanmamış: Google ile giriş bu ortamda kapalı
public sealed class GoogleSignInUnavailableException() : Exception("Google ile giriş yapılandırılmamış");
