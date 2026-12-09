using System.Numerics;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;

namespace FinSight.SharedKernel.Migrations;

public sealed partial class MigrationScript
{
    [GeneratedRegex(@"^(?<version>\d+)_(?<description>.+)\.sql$")]
    private static partial Regex NamePattern();

    public const string ResourcePrefix = "Database/Migrations/";

    private MigrationScript(string version, string description, string script, byte[] content)
    {
        Version = version;
        Description = description;
        Script = script;
        Content = content;
        Checksum = MigrationChecksum.Compute(content);
    }

    public string Version { get; }

    public string Description { get; }

    public string Script { get; }

    public byte[] Content { get; }

    public int Checksum { get; }

    public string Sql => new System.Text.UTF8Encoding(false).GetString(Content).TrimStart('﻿');

    public static MigrationScript Create(string fileName, byte[] content)
    {
        var m = NamePattern().Match(fileName);
        if (!m.Success)
        {
            throw new MigrationException($"Migration file name '{fileName}' does not match <version>_<description>.sql");
        }
        return new MigrationScript(
            BigInteger.Parse(m.Groups["version"].Value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
            m.Groups["description"].Value.Replace('_', ' '),
            fileName,
            content);
    }

    public static MigrationScript Create(string fileName, string sql) => Create(fileName, new System.Text.UTF8Encoding(false).GetBytes(sql));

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
