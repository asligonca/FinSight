namespace FinSight.Modules.Finance.Services.Import;

internal sealed record CsvRecord(int Line, IReadOnlyList<string> Cells)
{
    public bool IsBlank => Cells.All(c => c.Trim().Length == 0);
}
