using System.Globalization;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.Modules.Finance.Repositories;
using FinSight.Modules.Finance.Services.Import;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using TransactionEntity = FinSight.Modules.Finance.Entities.Transaction;
using TransactionImportEntity = FinSight.Modules.Finance.Entities.TransactionImport;

namespace FinSight.Modules.Finance.Services;

internal sealed class TransactionImportService(
    ITransactionImportRepository imports,
    ICategoryService categoryService,
    ICardService cardService,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : ITransactionImportService
{
    internal const string FingerprintUniqueConstraint = "uk_transactions_user_import_fingerprint";
    internal const string CategoryForeignKey = "fk_transactions_category";
    internal const string CategoryActiveTrigger = "trg_transactions_category_active";
    internal const string DefaultFileName = "import.csv";
    internal const string RowsInvalid = "Must contain between 1 and 1000 rows";
    internal const string CategoryNotFound = "Category not found";
    internal const string CategoryArchived = "Category is archived";
    internal const string CategoryTypeMismatch = "Transaction type must match the category type";
    internal const string CardNotFound = "Card not found";
    internal const string CardForeignKey = "fk_transactions_card";

    public async Task<ImportPreview> PreviewAsync(long userId, string fileName, byte[] content, CancellationToken cancellationToken = default, long? cardId = null)
    {
        await RequireCardAsync(userId, cardId, cancellationToken);
        var file = ImportFileReader.Read(content);
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var parsed = file.Rows.Select(r => ImportRowParser.Parse(r, file.Columns, today)).ToList();

        var categories = (await categoryService.ListAsync(userId, new CategoryListQuery(null, true), cancellationToken))
            .Where(c => !c.Archived)
            .ToList();

        var complete = parsed.Where(r => r.OccurredOn is not null && r.Type is not null && r.Amount is not null).ToList();
        var fingerprints = ImportValues.Fingerprints(complete.Select(r => (r.OccurredOn!.Value, r.Type!.Value, r.Amount!.Value, r.Description)), cardId);
        var existing = await imports.FindExistingFingerprintsAsync(userId, fingerprints, cancellationToken);
        var fingerprintByLine = new Dictionary<int, string>();
        for (var i = 0; i < complete.Count; i++)
        {
            fingerprintByLine[complete[i].Line] = fingerprints[i];
        }

        var manualKeys = complete.Count == 0
            ? []
            : await imports.ListManualKeysAsync(userId, complete.Min(r => r.OccurredOn!.Value), complete.Max(r => r.OccurredOn!.Value), cancellationToken);
        var recent = parsed.Any(r => r.Description is not null && r.Type is not null)
            ? await imports.ListRecentDescriptionCategoriesAsync(userId, cancellationToken)
            : [];
        var byDescription = new Dictionary<(CategoryType Type, string Key), long>();
        foreach (var item in recent)
        {
            byDescription.TryAdd((item.Type, ImportValues.Key(item.Description)), item.CategoryId);
        }

        var rows = new List<ImportPreviewRow>(parsed.Count);
        foreach (var row in parsed)
        {
            var alreadyImported = fingerprintByLine.TryGetValue(row.Line, out var fingerprint) && existing.Contains(fingerprint);
            var possibleDuplicate = row.Errors.Count == 0 && manualKeys.Contains(new TransactionKey(row.OccurredOn!.Value, row.Type!.Value, row.Amount!.Value));
            rows.Add(new ImportPreviewRow(
                row.Line,
                row.OccurredOn,
                row.Amount,
                row.Type,
                row.Description,
                row.CategoryName,
                Suggest(row, categories, byDescription),
                alreadyImported,
                possibleDuplicate,
                row.Errors));
        }

        return new ImportPreview(
            NormalizeFileName(fileName),
            rows.Count,
            rows.Count(r => r.Errors.Count == 0),
            rows.Count(r => r.AlreadyImported),
            rows,
            file.Bank,
            file.CardLastFour);
    }

    public async Task<ImportResult> ImportAsync(long userId, NewImport request, CancellationToken cancellationToken = default)
    {
        if (request.Rows.Count is < 1 or > FinanceLimits.ImportMaxRows)
        {
            throw TransactionValidationException.For("rows", RowsInvalid);
        }
        await RequireCardAsync(userId, request.CardId, cancellationToken);
        await ValidateCategoriesAsync(userId, request.Rows, cancellationToken);

        try
        {
            return await InsertAsync(userId, request, cancellationToken);
        }
        catch (DbUpdateException e) when (PostgresErrors.IsUniqueViolation(e, FingerprintUniqueConstraint) && !unitOfWork.InTransaction)
        {
            return await InsertAsync(userId, request, cancellationToken);
        }
    }

    public async Task<IReadOnlyList<ImportSummary>> ListAsync(long userId, CancellationToken cancellationToken = default)
        => await imports.ListAsync(userId, cancellationToken);

    public Task DeleteAsync(long userId, long importId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var import = await imports.FindAsync(userId, importId, ct) ?? throw new ImportNotFoundException(importId);
            imports.Remove(import);
            await imports.SaveChangesAsync(ct);
        }, cancellationToken);

    private Task<ImportResult> InsertAsync(long userId, NewImport request, CancellationToken cancellationToken)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var fingerprints = ImportValues.Fingerprints(request.Rows.Select(r => (r.OccurredOn, r.Type, r.Amount, r.Description)), request.CardId);
            var existing = await imports.FindExistingFingerprintsAsync(userId, fingerprints, ct);
            var fresh = Enumerable.Range(0, request.Rows.Count).Where(i => !existing.Contains(fingerprints[i])).ToList();
            var skipped = request.Rows.Count - fresh.Count;
            if (fresh.Count == 0)
            {
                return new ImportResult(null, 0, skipped);
            }

            var import = TransactionImportEntity.Create(userId, request.FileName, fresh.Count);
            imports.Add(import);
            await SaveAsync(ct);

            foreach (var i in fresh)
            {
                var row = request.Rows[i];
                imports.Add(TransactionEntity.CreateImported(userId, row.CategoryId, row.Type, row.Amount, row.OccurredOn, row.Description, import.Id, fingerprints[i], request.CardId));
            }
            await SaveAsync(ct);
            return new ImportResult(import.Id, fresh.Count, skipped);
        }, cancellationToken);

    private async Task RequireCardAsync(long userId, long? cardId, CancellationToken cancellationToken)
    {
        if (cardId is { } id && await cardService.FindAsync(userId, id, cancellationToken) is null)
        {
            throw TransactionValidationException.For("cardId", CardNotFound);
        }
    }

    private async Task ValidateCategoriesAsync(long userId, IReadOnlyList<NewImportRow> rows, CancellationToken cancellationToken)
    {
        var categories = (await categoryService.ListAsync(userId, new CategoryListQuery(null, true), cancellationToken)).ToDictionary(c => c.Id);
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        for (var i = 0; i < rows.Count; i++)
        {
            var key = "rows[" + i.ToString(CultureInfo.InvariantCulture) + "].categoryId";
            if (!categories.TryGetValue(rows[i].CategoryId, out var category))
            {
                errors[key] = [CategoryNotFound];
            }
            else if (category.Archived)
            {
                errors[key] = [CategoryArchived];
            }
            else if (category.Type != rows[i].Type)
            {
                errors[key] = [CategoryTypeMismatch];
            }
        }
        if (errors.Count > 0)
        {
            throw new TransactionValidationException(errors);
        }
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await imports.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (PostgresErrors.IsForeignKeyViolation(e, CategoryForeignKey))
        {
            throw TransactionValidationException.For("rows", CategoryNotFound);
        }
        catch (DbUpdateException e) when (PostgresErrors.IsCheckViolation(e, CategoryActiveTrigger))
        {
            throw TransactionValidationException.For("rows", CategoryArchived);
        }
        catch (DbUpdateException e) when (PostgresErrors.IsForeignKeyViolation(e, CardForeignKey))
        {
            throw TransactionValidationException.For("cardId", CardNotFound);
        }
    }

    private static long? Suggest(ParsedImportRow row, List<CategoryResponse> categories, Dictionary<(CategoryType Type, string Key), long> byDescription)
    {
        if (row.Type is not { } type)
        {
            return null;
        }
        if (row.CategoryName is not null)
        {
            var nameKey = ImportValues.Key(row.CategoryName);
            var match = nameKey.Length == 0 ? null : categories.FirstOrDefault(c => c.Type == type && ImportValues.Key(c.Name) == nameKey);
            if (match is not null)
            {
                return match.Id;
            }
        }
        if (row.Description is not null && byDescription.TryGetValue((type, ImportValues.Key(row.Description)), out var categoryId)
            && categories.Any(c => c.Id == categoryId))
        {
            return categoryId;
        }
        var ofType = categories.Where(c => c.Type == type).Select(c => (c.Id, c.Name)).ToList();
        if (CategoryKeywords.Match(row.Description, type, ofType) is { } keywordMatch)
        {
            return keywordMatch;
        }
        if (TransferHints.LooksLikeTransfer(row.Description))
        {
            return TransferHints.Category(ofType);
        }
        return CategoryKeywords.Other(ofType);
    }

    private static string NormalizeFileName(string fileName)
    {
        var name = Path.GetFileName((fileName ?? string.Empty).Replace('\\', '/')).Trim();
        if (name.Length == 0)
        {
            return DefaultFileName;
        }
        return name.Length > FinanceLimits.ImportFileNameMax ? name[..FinanceLimits.ImportFileNameMax] : name;
    }
}
