namespace FinSight.Modules.Finance.Dtos;

public sealed record ImportResult(long? ImportId, int Imported, int SkippedAlreadyImported);
