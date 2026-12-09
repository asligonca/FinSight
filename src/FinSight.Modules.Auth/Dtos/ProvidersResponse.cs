namespace FinSight.Modules.Auth.Dtos;

public sealed record ProvidersResponse(IReadOnlyList<AuthProvider> Providers);
