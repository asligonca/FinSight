using FinSight.Modules.Finance.Dtos;

namespace FinSight.Modules.Finance.Services;

internal static class DefaultCategories
{
    public static readonly IReadOnlyList<NewCategory> All =
    [
        new("Market", CategoryType.EXPENSE, "#F57C00", "cart"),
        new("Faturalar", CategoryType.EXPENSE, "#FBC02D", "receipt"),
        new("Ulaşım", CategoryType.EXPENSE, "#1E88E5", "car"),
        new("Yeme içme", CategoryType.EXPENSE, "#E53935", "coffee"),
        new("Kira", CategoryType.EXPENSE, "#6D4C41", "home"),
        new("Sağlık", CategoryType.EXPENSE, "#D81B60", "heart"),
        new("Eğlence", CategoryType.EXPENSE, "#8E24AA", "film"),
        new("Giyim", CategoryType.EXPENSE, "#00ACC1", "shirt"),
        new("Diğer", CategoryType.EXPENSE, "#757575", "dots"),
        new("Maaş", CategoryType.INCOME, "#2E7D32", "wallet"),
        new("Ek gelir", CategoryType.INCOME, "#43A047", "briefcase"),
        new("Diğer", CategoryType.INCOME, "#7CB342", "dots"),
    ];
}
