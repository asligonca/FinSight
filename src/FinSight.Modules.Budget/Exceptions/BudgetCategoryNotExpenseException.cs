namespace FinSight.Modules.Budget.Exceptions;

public sealed class BudgetCategoryNotExpenseException(long categoryId) : Exception("bütçe yalnızca gider kategorisine açılır:" + categoryId);
