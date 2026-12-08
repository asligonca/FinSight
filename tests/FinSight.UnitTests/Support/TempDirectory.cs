namespace FinSight.UnitTests.Support;

// Her test kendi geçici dizinini alır, bitince siler (.env arama testleri için)
public sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        // Gerçek repo kökünün .env'ine takılmamak için /tmp altında, yukarıda .env OLMAYAN bir yer
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "finsight-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Write(string relativePath, string content)
    {
        var full = System.IO.Path.Combine(Path, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
