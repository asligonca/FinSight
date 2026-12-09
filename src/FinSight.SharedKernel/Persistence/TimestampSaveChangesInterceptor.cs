using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace FinSight.SharedKernel.Persistence;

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

        context.ChangeTracker.DetectChanges();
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
                    if (Find(entry, CreatedAtColumn) is { } createdAt)
                    {
                        createdAt.IsModified = false;
                    }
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
