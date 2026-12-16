namespace FinSight.Modules.Finance.Dtos;

public static class FinanceLimits
{
    public const int NameMax = 50;

    public const int DescriptionMax = 200;

    public const int SearchMax = 100;

    public const decimal MaxAmount = 999_999_999_999.99m;

    public static readonly DateOnly MinDate = new(1900, 1, 1);

    public const int MaxFutureYears = 1;

    public const int DefaultPageSize = 20;

    public const int MaxPageSize = 100;
}
