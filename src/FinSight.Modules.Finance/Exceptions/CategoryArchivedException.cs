namespace FinSight.Modules.Finance.Exceptions;

public sealed class CategoryArchivedException(long categoryId) : Exception("kategori arşivlenmiş:" + categoryId);
