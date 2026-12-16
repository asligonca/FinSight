namespace FinSight.Modules.Finance.Services.Import;

internal sealed record ImportColumns(int Date, int Amount, int? Description, int? Category, int? Type)
{
    private static readonly string[] DateNames = ["tarih", "islemtarihi", "date", "transactiondate"];
    private static readonly string[] AmountNames = ["tutar", "miktar", "amount", "tutartl"];
    private static readonly string[] DescriptionNames = ["aciklama", "description", "detay"];
    private static readonly string[] CategoryNames = ["kategori", "category"];
    private static readonly string[] TypeNames = ["tur", "tip", "type", "islemturu"];

    public static ImportColumns? Find(IReadOnlyList<string> header)
    {
        var keys = header.Select(ImportValues.Key).ToList();
        var date = IndexOf(keys, DateNames);
        var amount = IndexOf(keys, AmountNames);
        if (date is null || amount is null)
        {
            return null;
        }
        return new ImportColumns(date.Value, amount.Value, IndexOf(keys, DescriptionNames), IndexOf(keys, CategoryNames), IndexOf(keys, TypeNames));
    }

    private static int? IndexOf(List<string> keys, string[] names)
    {
        var index = keys.FindIndex(k => names.Contains(k, StringComparer.Ordinal));
        return index < 0 ? null : index;
    }
}
