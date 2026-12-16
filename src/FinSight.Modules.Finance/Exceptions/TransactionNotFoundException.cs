namespace FinSight.Modules.Finance.Exceptions;

public sealed class TransactionNotFoundException(long transactionId) : Exception("işlem bulunamadı:" + transactionId);
