using System.Numerics;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;

namespace FinSight.SharedKernel.Migrations;

// Flyway sürümlü migration: V<sürüm>__<açıklama>.sql
public sealed partial class MigrationScript
{
    [GeneratedRegex(@"^V(?<version>\d+(?:[._]\d+)*)__(?<description>.+)\.sql$")]
    private static partial Regex NamePattern();

    public const string ResourcePrefix = "db/migration/";

    private MigrationScript(string version, string description, string script, byte[] content)
    {
        Version = version;
        Description = description;
        Script = script;
        Content = content;
        Checksum = FlywayChecksum.Compute(content);
    }

    // Flyway sürüm dizgesi: "1", "1.1" ("_" noktaya çevrilir)
    public string Version { get; }

    // Flyway: alt çizgiler boşluğa çevrilir ("create_users" -> "create users")
    public string Description { get; }

    // flyway_schema_history.script: dosya adı
    public string Script { get; }

    public byte[] Content { get; }

    public int Checksum { get; }

    public string Sql => new System.Text.UTF8Encoding(false).GetString(Content).TrimStart('﻿');

    public static MigrationScript Create(string fileName, byte[] content)
    {
        var m = NamePattern().Match(fileName);
        if (!m.Success)
        {
            throw new MigrationException($"Migration file name '{fileName}' does not match V<version>__<description>.sql");
        }
        return new MigrationScript(
            m.Groups["version"].Value.Replace('_', '.'),
            m.Groups["description"].Value.Replace('_', ' '),
            fileName,
            content);
    }

    public static MigrationScript Create(string fileName, string sql) => Create(fileName, new System.Text.UTF8Encoding(false).GetBytes(sql));

    // Api assembly'sinde EmbeddedResource olarak gömülü db/migration/*.sql dosyalarını sürüm sırasıyla yükler
    public static IReadOnlyList<MigrationScript> LoadEmbedded(Assembly assembly)
    {
        var scripts = new List<MigrationScript>();
        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal) || !name.EndsWith(".sql", StringComparison.Ordinal))
            {
                continue;
            }

            using var stream = assembly.GetManifestResourceStream(name)!;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            scripts.Add(Create(name[ResourcePrefix.Length..], ms.ToArray()));
        }

        var duplicate = scripts.GroupBy(s => CompareKey(s.Version)).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new MigrationException($"Found more than one migration with version {duplicate.First().Version}");
        }
        return scripts.OrderBy(s => s, Comparer<MigrationScript>.Create((a, b) => CompareVersions(a.Version, b.Version))).ToList();
    }

    private static string CompareKey(string version) => string.Join('.', version.Split('.').Select(p => BigInteger.Parse(p, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)));

    // Sayısal sürüm karşılaştırma ("2" < "10", "1" < "1.1")
    public static int CompareVersions(string a, string b)
    {
        var pa = a.Split('.');
        var pb = b.Split('.');
        for (var i = 0; i < Math.Max(pa.Length, pb.Length); i++)
        {
            var x = i < pa.Length ? BigInteger.Parse(pa[i], CultureInfo.InvariantCulture) : BigInteger.Zero;
            var y = i < pb.Length ? BigInteger.Parse(pb[i], CultureInfo.InvariantCulture) : BigInteger.Zero;
            var c = x.CompareTo(y);
            if (c != 0)
            {
                return c;
            }
        }
        return 0;
    }
}
