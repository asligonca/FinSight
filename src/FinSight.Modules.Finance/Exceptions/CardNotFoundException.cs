namespace FinSight.Modules.Finance.Exceptions;

public sealed class CardNotFoundException(long cardId) : Exception("kart bulunamadı:" + cardId);
