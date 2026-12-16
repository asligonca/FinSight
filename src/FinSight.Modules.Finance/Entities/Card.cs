using System.Text.RegularExpressions;
using FinSight.Modules.Finance.Dtos;

namespace FinSight.Modules.Finance.Entities;

internal sealed partial class Card
{
    public const int LastFourLength = 4;

    internal const string BalanceRequired = "Balance is required for a debit card";
    internal const string BalanceNotAllowed = "Balance must be empty for a credit card";
    internal const string BalanceNegative = "Balance must be 0 or greater";
    internal const string CreditLimitRequired = "Credit limit is required for a credit card";
    internal const string CreditLimitNotAllowed = "Credit limit must be empty for a debit card";
    internal const string CreditLimitNotPositive = "Credit limit must be greater than 0";
    internal const string AvailableLimitRequired = "Available limit is required for a credit card";
    internal const string AvailableLimitNotAllowed = "Available limit must be empty for a debit card";
    internal const string AvailableLimitNegative = "Available limit must be 0 or greater";
    internal const string AvailableLimitTooHigh = "Available limit cannot be greater than the credit limit";

    private Card()
    {
    }

    public long Id { get; private set; }

    public long UserId { get; private set; }

    public CardType Type { get; private set; }

    public string Name { get; private set; } = null!;

    public string BankName { get; private set; } = null!;

    public string? LastFour { get; private set; }

    public string Color { get; private set; } = null!;

    public decimal? Balance { get; private set; }

    public decimal? CreditLimit { get; private set; }

    public decimal? AvailableLimit { get; private set; }

    public DateTimeOffset AmountsUpdatedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public decimal? UsedAmount => Type == CardType.CREDIT ? Used(CreditLimit, AvailableLimit) : null;

    public decimal? UsagePercent => Type == CardType.CREDIT ? Usage(CreditLimit, AvailableLimit) : null;

    internal static decimal? Used(decimal? creditLimit, decimal? availableLimit)
        => creditLimit is { } limit && availableLimit is { } available ? Math.Max(0m, limit - available) : null;

    internal static decimal? Usage(decimal? creditLimit, decimal? availableLimit)
        => Used(creditLimit, availableLimit) is { } used && creditLimit is { } limit && limit > 0
            ? decimal.Round(used / limit * 100m, 1, MidpointRounding.AwayFromZero)
            : null;

    public static Card Create(long userId, NewCard card, DateTimeOffset now)
    {
        var entity = new Card { UserId = userId };
        entity.Rename(card.Name);
        entity.ChangeBankName(card.BankName);
        entity.ChangeLastFour(card.LastFour);
        entity.ChangeColor(card.Color);
        entity.SetAmounts(card.Type, card.Balance, card.CreditLimit, card.AvailableLimit, now);
        return entity;
    }

    public void Rename(string name) => Name = RequireText(name, nameof(name), "kart adı");

    public void ChangeBankName(string bankName) => BankName = RequireText(bankName, nameof(bankName), "banka adı");

    public void ChangeLastFour(string? lastFour)
    {
        if (lastFour is not null && !LastFourPattern().IsMatch(lastFour))
        {
            throw new ArgumentException("son 4 hane tam 4 rakam olmalı", nameof(lastFour));
        }
        LastFour = lastFour;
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

    public void SetAmounts(CardType type, decimal? balance, decimal? creditLimit, decimal? availableLimit, DateTimeOffset now)
    {
        if (ValidateAmounts(type, balance, creditLimit, availableLimit).Count > 0)
        {
            throw new ArgumentException("kart tutarları kart türüne uygun değil");
        }
        var changed = Type != type || Balance != balance || CreditLimit != creditLimit || AvailableLimit != availableLimit || AmountsUpdatedAt == default;
        Type = type;
        Balance = balance;
        CreditLimit = creditLimit;
        AvailableLimit = availableLimit;
        if (changed)
        {
            RestartActivity(now);
        }
    }

    internal void RestartActivity(DateTimeOffset now) => AmountsUpdatedAt = now.ToUniversalTime();

    public static Dictionary<string, List<string>> ValidateAmounts(CardType type, decimal? balance, decimal? creditLimit, decimal? availableLimit)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (type == CardType.DEBIT)
        {
            if (balance is null)
            {
                errors["balance"] = [BalanceRequired];
            }
            else if (balance < 0)
            {
                errors["balance"] = [BalanceNegative];
            }
            if (creditLimit is not null)
            {
                errors["creditLimit"] = [CreditLimitNotAllowed];
            }
            if (availableLimit is not null)
            {
                errors["availableLimit"] = [AvailableLimitNotAllowed];
            }
            return errors;
        }

        if (balance is not null)
        {
            errors["balance"] = [BalanceNotAllowed];
        }
        if (creditLimit is null)
        {
            errors["creditLimit"] = [CreditLimitRequired];
        }
        else if (creditLimit <= 0)
        {
            errors["creditLimit"] = [CreditLimitNotPositive];
        }
        if (availableLimit is null)
        {
            errors["availableLimit"] = [AvailableLimitRequired];
        }
        else if (availableLimit < 0)
        {
            errors["availableLimit"] = [AvailableLimitNegative];
        }
        else if (creditLimit is { } limit && limit > 0 && availableLimit > limit)
        {
            errors["availableLimit"] = [AvailableLimitTooHigh];
        }
        return errors;
    }

    private static string RequireText(string value, string parameter, string label)
    {
        ArgumentNullException.ThrowIfNull(value, parameter);
        var normalized = Category.Normalize(value);
        if (normalized.Length == 0)
        {
            throw new ArgumentException(label + " boş olamaz", parameter);
        }
        if (normalized.Length > FinanceLimits.NameMax)
        {
            throw new ArgumentException(label + " en fazla " + FinanceLimits.NameMax + " karakter olabilir", parameter);
        }
        return normalized;
    }

    [GeneratedRegex("^[0-9]{4}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex LastFourPattern();

    [GeneratedRegex("^#[0-9A-F]{6}$")]
    private static partial Regex ColorPattern();

    public override bool Equals(object? obj)
        => ReferenceEquals(this, obj) || (obj is Card other && Id != 0 && Id == other.Id);

    public override int GetHashCode() => typeof(Card).GetHashCode();
}
