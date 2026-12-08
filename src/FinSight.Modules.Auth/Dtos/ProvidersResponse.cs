namespace FinSight.Modules.Auth.Dtos;

// Kullanıcının bağlı giriş yöntemleri: frontend hassas işlemde "şifre mi, Google mı" soracağını buradan bilir
public sealed record ProvidersResponse(IReadOnlyList<AuthProvider> Providers);
