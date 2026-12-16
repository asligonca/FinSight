namespace FinSight.Modules.Finance.Exceptions;

public sealed class ImportNotFoundException(long importId) : Exception("içe aktarma bulunamadı:" + importId);
