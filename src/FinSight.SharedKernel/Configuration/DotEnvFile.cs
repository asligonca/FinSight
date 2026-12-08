namespace FinSight.SharedKernel.Configuration;

// Java: spring.config.import=optional:file:.env[.properties] — çalışma dizinindeki .env okunur, ortam değişkenleri onu EZER.
// .NET'te çalışma dizini bin/ altında olabildiği için dosya, çalışma dizininden YUKARI doğru aranır (repo kökündeki .env bulunur).
public static class DotEnvFile
{
    public static IReadOnlyDictionary<string, string> Parse(string content)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r').TrimStart();
            if (line.Length == 0 || line[0] == '#' || line[0] == '!')
            {
                continue;
            }

            // .properties biçimi: ayırıcı '=' ya da ':'; biz yalnızca '=' kullanıyoruz (.env'de ':' değer içinde yaygın, örn. URL)
            var eq = line.IndexOf('=');
            if (eq <= 0)
            {
                continue;
            }

            var key = line[..eq].Trim();
            if (key.StartsWith("export ", StringComparison.Ordinal))
            {
                key = key[7..].TrimStart();
            }
            var value = line[(eq + 1)..].Trim();
            // docker compose da aynı .env'i okuduğu için eşleşen çift tırnak/kesme sarmalayıcı soyulur
            if (value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
            {
                value = value[1..^1];
            }
            result[key] = value;
        }
        return result;
    }

    // startDirectory'den köke doğru ilk .env; yoksa boş sözlük (Java'daki "optional:")
    public static IReadOnlyDictionary<string, string> Load(string? startDirectory)
    {
        var path = Find(startDirectory);
        return path is null ? new Dictionary<string, string>() : Parse(File.ReadAllText(path));
    }

    public static string? Find(string? startDirectory)
    {
        if (string.IsNullOrEmpty(startDirectory))
        {
            return null;
        }

        for (var dir = new DirectoryInfo(startDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, ".env");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }
        return null;
    }
}
