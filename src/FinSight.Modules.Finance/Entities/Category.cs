using System.Text;
using System.Text.RegularExpressions;
using FinSight.Modules.Finance.Dtos;
using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Finance.Entities;

internal sealed partial class Category
{
    private Category()
    {
    }

    private Category(long userId, string name, CategoryType type, string color, string icon)
    {
        UserId = userId;
        Type = type;
        Rename(name);
        ChangeColor(color);
        ChangeIcon(icon);
    }

    public long Id { get; private set; }

    public long UserId { get; private set; }

    public string Name { get; private set; } = null!;

    public CategoryType Type { get; private set; }

    public string Color { get; private set; } = null!;

    public string Icon { get; private set; } = null!;

    public DateTimeOffset? ArchivedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsArchived => ArchivedAt is not null;

    public static Category Create(long userId, string name, CategoryType type, string color, string icon)
        => new(userId, name, type, color, icon);

    public void Rename(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var normalized = Normalize(name);
        if (normalized.Length == 0)
        {
            throw new ArgumentException("kategori adı boş olamaz", nameof(name));
        }
        if (normalized.Length > FinanceLimits.NameMax)
        {
            throw new ArgumentException("kategori adı en fazla " + FinanceLimits.NameMax + " karakter olabilir", nameof(name));
        }
        Name = normalized;
    }

    public void ChangeColor(string color)
    {
        ArgumentNullException.ThrowIfNull(color);
        var upper = color.ToUpperInvariant();
        if (!ColorPattern().IsMatch(upper))
        {
            throw new ArgumentException("renk #RRGGBB biçiminde olmalı", nameof(color));
        }
        Color = upper;
    }

    public void ChangeIcon(string icon)
    {
        ArgumentNullException.ThrowIfNull(icon);
        if (!CategoryIcons.All.Contains(icon))
        {
            throw new ArgumentException("ikon desteklenmiyor", nameof(icon));
        }
        Icon = icon;
    }

    public void Archive(DateTimeOffset now)
    {
        if (ArchivedAt is not null)
        {
            return;
        }
        ArchivedAt = now.ToUniversalTime();
    }

    public void Unarchive() => ArchivedAt = null;

    internal static string Normalize(string name)
    {
        var builder = new StringBuilder(name.Length);
        var pendingSpace = false;
        foreach (var rune in TextNormalizer.Trim(name).EnumerateRunes())
        {
            if (TextNormalizer.IsWhitespace(rune.Value))
            {
                pendingSpace = true;
                continue;
            }
            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }
            builder.Append(rune.ToString());
        }
        return builder.ToString();
    }

    [GeneratedRegex("^#[0-9A-F]{6}$")]
    private static partial Regex ColorPattern();

    public override bool Equals(object? obj)
        => ReferenceEquals(this, obj) || (obj is Category other && Id != 0 && Id == other.Id);

    public override int GetHashCode() => typeof(Category).GetHashCode();
}
