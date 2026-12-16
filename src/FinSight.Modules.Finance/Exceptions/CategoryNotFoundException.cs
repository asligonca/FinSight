namespace FinSight.Modules.Finance.Exceptions;

public sealed class CategoryNotFoundException(long categoryId) : Exception("kategori bulunamadı:" + categoryId);
