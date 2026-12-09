using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace FinSight.SharedKernel.Configuration;

public sealed class SettingsReader
{
    private readonly Func<string, string?> _primary;
    private readonly IReadOnlyDictionary<string, string> _dotEnv;

    public SettingsReader(Func<string, string?> primary, IReadOnlyDictionary<string, string>? dotEnv = null)
    {
        _primary = primary;
        _dotEnv = dotEnv ?? new Dictionary<string, string>();
    }

    public static SettingsReader FromEnvironment(string? searchStart = null)
        => new(Environment.GetEnvironmentVariable, LoadDotEnv(searchStart));

    public static SettingsReader FromConfiguration(IConfiguration configuration, string? searchStart = null)
        => new(name => configuration[name], LoadDotEnv(searchStart));

    private static IReadOnlyDictionary<string, string> LoadDotEnv(string? searchStart)
    {
        var path = DotEnvFile.Find(searchStart ?? Directory.GetCurrentDirectory())
                   ?? DotEnvFile.Find(AppContext.BaseDirectory);
        return path is null ? new Dictionary<string, string>() : DotEnvFile.Parse(File.ReadAllText(path));
    }

    public string? Get(string name)
        => _primary(name) ?? (_dotEnv.TryGetValue(name, out var v) ? v : null);

    public string Get(string name, string defaultValue) => Get(name) ?? defaultValue;

    public string Require(string name)
        => Get(name) ?? throw new SettingsException($"Required setting {name} is not set");

    public bool GetJavaMailBool(string name)
        => string.Equals(Get(name), "true", StringComparison.OrdinalIgnoreCase);

    public bool GetBool(string name, bool defaultValue)
    {
        var raw = Get(name);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return defaultValue;
        }

        return raw.Trim().ToLowerInvariant() switch
        {
            "true" or "on" or "yes" or "1" => true,
            "false" or "off" or "no" or "0" => false,
            _ => throw new SettingsException($"Setting {name} is not a valid boolean"),
        };
    }

    public int GetInt(string name, int defaultValue)
    {
        var raw = Get(name);
        if (raw is null)
        {
            return defaultValue;
        }
        return int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
            ? n
            : throw new SettingsException($"Setting {name} is not a valid integer");
    }

    public TimeSpan GetDuration(string name, string defaultValue)
    {
        try
        {
            return DurationParser.Parse(Get(name, defaultValue));
        }
        catch (SettingsException e)
        {
            throw new SettingsException($"Setting {name} is not a valid duration", e);
        }
    }
}
