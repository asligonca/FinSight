namespace FinSight.Modules.Finance.Exceptions;

public sealed class CategoryTypeMismatchException(long categoryId) : Exception("işlem türü kategori türüyle aynı olmalı:" + categoryId);
