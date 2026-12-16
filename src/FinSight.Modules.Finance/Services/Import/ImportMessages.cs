namespace FinSight.Modules.Finance.Services.Import;

internal static class ImportMessages
{
    internal const string AmountNotPositive = "Amount must be greater than 0";
    internal const string AmountTooManyDecimals = "Amount can have at most 2 decimal places";
    internal const string AmountTooLarge = "Amount is too large";
    internal const string DateTooOld = "Date must be on or after 1900-01-01";
    internal const string DateTooFar = "Date can be at most one year in the future";
    internal const string DescriptionTooLong = "Description must be at most 200 characters";
}
