namespace FinSight.Modules.Finance.Exceptions;

public sealed class CardNameTakenException(string name) : Exception("Bu kart adı zaten kullanılıyor: " + name);
