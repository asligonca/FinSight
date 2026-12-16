namespace FinSight.Modules.Finance.Dtos;

public sealed record ImportPreview(
    string FileName,
    int TotalRows,
    int ValidRows,
    int AlreadyImportedRows,
    IReadOnlyList<ImportPreviewRow> Rows);
