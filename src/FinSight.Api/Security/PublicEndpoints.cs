namespace FinSight.Api.Security;

public static class PublicEndpoints
{
    private static readonly HashSet<(string Method, string Path)> MethodAndPath =
    [
        ("POST", "/api/auth/register"),
        ("POST", "/api/auth/login"),
        ("POST", "/api/auth/restore"),
        ("POST", "/api/auth/refresh"),
        ("POST", "/api/auth/logout"),
        ("POST", "/api/auth/google"),
        ("POST", "/api/auth/google/restore"),
        ("GET", "/api/health"),
        ("GET", "/api/auth/verify-email"),
        ("POST", "/api/auth/verify-email"),
    ];

    private static readonly HashSet<string> AnyMethodPaths = ["/error"];

    public static IReadOnlyCollection<(string Method, string Path)> Entries => MethodAndPath;

    public static bool IsPublic(string method, string? path)
        => path is not null && (AnyMethodPaths.Contains(path) || MethodAndPath.Contains((method, path)));
}
