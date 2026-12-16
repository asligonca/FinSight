using FinSight.Modules.Finance.Dtos;

namespace FinSight.Modules.Finance.Services;

public interface ITransactionImportService
{
    Task<ImportPreview> PreviewAsync(long userId, string fileName, byte[] content, CancellationToken cancellationToken = default, long? cardId = null);

    Task<ImportResult> ImportAsync(long userId, NewImport request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ImportSummary>> ListAsync(long userId, CancellationToken cancellationToken = default);

    Task DeleteAsync(long userId, long importId, CancellationToken cancellationToken = default);
}
