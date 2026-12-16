using FinSight.Modules.Finance.Dtos;

namespace FinSight.Modules.Finance.Entities;

internal sealed class TransactionImport
{
    private TransactionImport()
    {
    }

    private TransactionImport(long userId, string fileName, int rowCount)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > FinanceLimits.ImportFileNameMax)
        {
            throw new ArgumentException("dosya adı boş olamaz ve en fazla " + FinanceLimits.ImportFileNameMax + " karakter olabilir", nameof(fileName));
        }
        if (rowCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rowCount), "en az bir satır olmalı");
        }
        UserId = userId;
        FileName = fileName;
        RowCount = rowCount;
    }

    public long Id { get; private set; }

    public long UserId { get; private set; }

    public string FileName { get; private set; } = null!;

    public int RowCount { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static TransactionImport Create(long userId, string fileName, int rowCount) => new(userId, fileName, rowCount);

    public override bool Equals(object? obj)
        => ReferenceEquals(this, obj) || (obj is TransactionImport other && Id != 0 && Id == other.Id);

    public override int GetHashCode() => typeof(TransactionImport).GetHashCode();
}
