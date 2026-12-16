using FinSight.Modules.Finance.Dtos;

namespace FinSight.Modules.Finance.Entities;

internal sealed class Transaction
{
    public const int FingerprintMax = 64;

    private Transaction()
    {
    }

    private Transaction(long userId, long categoryId, CategoryType type, decimal amount, DateOnly occurredOn, string? description)
    {
        UserId = userId;
        MoveTo(categoryId, type);
        ChangeAmount(amount);
        ChangeDate(occurredOn);
        ChangeDescription(description);
    }

    public long Id { get; private set; }

    public long UserId { get; private set; }

    public long CategoryId { get; private set; }

    public CategoryType Type { get; private set; }

    public decimal Amount { get; private set; }

    public DateOnly OccurredOn { get; private set; }

    public string? Description { get; private set; }

    public TransactionSource Source { get; private set; } = TransactionSource.MANUAL;

    public long? ImportId { get; private set; }

    public string? ImportFingerprint { get; private set; }

    public long? CardId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Transaction Create(long userId, long categoryId, CategoryType type, decimal amount, DateOnly occurredOn, string? description)
        => new(userId, categoryId, type, amount, occurredOn, description);

    public static Transaction CreateImported(long userId, long categoryId, CategoryType type, decimal amount, DateOnly occurredOn, string? description, long importId, string fingerprint, long? cardId = null)
    {
        if (importId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(importId), "içe aktarma id pozitif olmalı");
        }
        ArgumentException.ThrowIfNullOrEmpty(fingerprint);
        if (fingerprint.Length > FingerprintMax)
        {
            throw new ArgumentException("parmak izi en fazla " + FingerprintMax + " karakter olabilir", nameof(fingerprint));
        }
        return new Transaction(userId, categoryId, type, amount, occurredOn, description)
        {
            Source = TransactionSource.IMPORT,
            ImportId = importId,
            ImportFingerprint = fingerprint,
            CardId = RequireCardId(cardId),
        };
    }

    public void AssignCard(long? cardId) => CardId = RequireCardId(cardId);

    private static long? RequireCardId(long? cardId)
    {
        if (cardId is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cardId), "kart id pozitif olmalı");
        }
        return cardId;
    }

    public void MoveTo(long categoryId, CategoryType type)
    {
        if (categoryId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(categoryId), "kategori id pozitif olmalı");
        }
        CategoryId = categoryId;
        Type = type;
    }

    public void ChangeAmount(decimal amount)
    {
        if (amount <= 0 || amount > FinanceLimits.MaxAmount)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "tutar 0'dan büyük ve " + FinanceLimits.MaxAmount + " ya da daha küçük olmalı");
        }
        if (decimal.Round(amount, 2) != amount)
        {
            throw new ArgumentException("tutar en fazla 2 ondalık basamak içerebilir", nameof(amount));
        }
        Amount = amount;
    }

    public void ChangeDate(DateOnly occurredOn) => OccurredOn = occurredOn;

    public void ChangeDescription(string? description)
    {
        if (description is not null && description.Length > FinanceLimits.DescriptionMax)
        {
            throw new ArgumentException("açıklama en fazla " + FinanceLimits.DescriptionMax + " karakter olabilir", nameof(description));
        }
        Description = description;
    }

    public override bool Equals(object? obj)
        => ReferenceEquals(this, obj) || (obj is Transaction other && Id != 0 && Id == other.Id);

    public override int GetHashCode() => typeof(Transaction).GetHashCode();
}
