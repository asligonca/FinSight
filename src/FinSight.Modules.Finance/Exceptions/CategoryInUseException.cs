namespace FinSight.Modules.Finance.Exceptions;

public sealed class CategoryInUseException(long categoryId) : Exception("Kategoriye bağlı işlemler var, silinemez:" + categoryId);
