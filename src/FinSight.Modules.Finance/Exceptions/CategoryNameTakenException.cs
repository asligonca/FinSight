namespace FinSight.Modules.Finance.Exceptions;

public sealed class CategoryNameTakenException(string name) : Exception("Bu kategori adı zaten kullanılıyor: " + name);
