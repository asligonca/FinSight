using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace FinSight.SharedKernel.Persistence;

// Java: @CreationTimestamp created_at (updatable=false) ve @UpdateTimestamp updated_at (yalnız User'da).
// Hibernate davranışı: INSERT'te created_at = şimdi; updated_at VARSA INSERT'te de UPDATE'te de şimdi (kirli entity için).
// Kolonlar C# özellik adına değil KOLON ADINA (created_at / updated_at) göre bulunur; yalnızca modelde olan kolon yazılır
// (user_identities, refresh_tokens vb. updated_at'e sahip değildir). Tek zaman kaynağı TimeProvider (karar #6).
public sealed class TimestampSaveChangesInterceptor(TimeProvider timeProvider) : SaveChangesInterceptor
{
    private const string CreatedAtColumn = "created_at";
    private const string UpdatedAtColumn = "updated_at";

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Apply(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Apply(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Apply(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        // Hibernate "kirli mi?" kontrolünün karşılığı: önce değişiklikleri tespit et, sonra Modified durumuna bak
        context.ChangeTracker.DetectChanges();
        // Npgsql timestamptz için yalnızca UTC ofsetli DateTimeOffset kabul eder
        var now = timeProvider.GetUtcNow().ToUniversalTime();

        foreach (var entry in context.ChangeTracker.Entries())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    Set(entry, CreatedAtColumn, now);
                    Set(entry, UpdatedAtColumn, now);
                    break;
                case EntityState.Modified when entry.Properties.Any(p => p.IsModified):
                    Set(entry, UpdatedAtColumn, now);
                    // updatable=false: created_at hiçbir koşulda güncellenmez
                    Find(entry, CreatedAtColumn)?.Let(p => p.IsModified = false);
                    break;
            }
        }
    }

    private static void Set(EntityEntry entry, string column, DateTimeOffset value)
    {
        var property = Find(entry, column);
        if (property is null)
        {
            return;
        }

        var clr = Nullable.GetUnderlyingType(property.Metadata.ClrType) ?? property.Metadata.ClrType;
        if (clr != typeof(DateTimeOffset))
        {
            throw new InvalidOperationException(
                $"Column '{column}' of {entry.Metadata.DisplayName()} must be mapped to DateTimeOffset (timestamptz), but is {clr.Name}");
        }
        property.CurrentValue = value;
    }

    private static PropertyEntry? Find(EntityEntry entry, string column)
    {
        foreach (var property in entry.Properties)
        {
            if (property.Metadata.GetColumnName() == column)
            {
                return property;
            }
        }
        return null;
    }
}

internal static class ObjectExtensions
{
    public static void Let<T>(this T value, Action<T> action) => action(value);
}
