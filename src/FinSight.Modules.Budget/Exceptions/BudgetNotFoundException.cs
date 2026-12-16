namespace FinSight.Modules.Budget.Exceptions;

public sealed class BudgetNotFoundException(long budgetId) : Exception("bütçe bulunamadı:" + budgetId);
