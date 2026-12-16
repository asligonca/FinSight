namespace FinSight.Modules.Finance.Services.Import.Statements;

/// <summary>The text of a PDF statement, page by page, as lines of cells read left to right.</summary>
internal sealed record StatementText(string Producer, IReadOnlyList<StatementPage> Pages)
{
    public IEnumerable<StatementLine> Lines => Pages.SelectMany(p => p.Lines);
}

internal sealed record StatementPage(int Number, IReadOnlyList<StatementLine> Lines);

/// <summary>One printed line. Cells are runs of text separated by a wide gap, like table columns.</summary>
internal sealed record StatementLine(double Top, IReadOnlyList<StatementCell> Cells)
{
    public string Text => string.Join(" ", Cells.Select(c => c.Text));
}

internal sealed record StatementCell(double Left, double Right, string Text);
