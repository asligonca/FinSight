using FinSight.SharedKernel.Configuration;

namespace FinSight.UnitTests.Support;

public static class TestSettings
{
    public const string ValidJwtSecret = "dGVzdC1qd3Qtc2VjcmV0LXRlc3Qtand0LXNlY3JldC0xMjM0NTY3OA==";

    public static SettingsReader Reader(IDictionary<string, string>? env = null, IReadOnlyDictionary<string, string>? dotEnv = null)
    {
        var source = env ?? new Dictionary<string, string>();
        return new SettingsReader(name => source.TryGetValue(name, out var v) ? v : null, dotEnv);
    }

    public static Dictionary<string, string> Minimal() => new()
    {
        ["JWT_SECRET"] = ValidJwtSecret,
        ["DB_PASSWORD"] = "pw",
    };
}
