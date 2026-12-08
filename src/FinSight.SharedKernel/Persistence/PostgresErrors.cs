using Npgsql;

namespace FinSight.SharedKernel.Persistence;

// Java isUniqueViolation: hata zincirinde kısıt ihlalini bulup kısıt ADINA bakar (DataIntegrityViolationException -> ConstraintViolationException).
// EF karşılığı: DbUpdateException -> PostgresException (SqlState 23505 = unique_violation, ConstraintName = uk_... adı).
public static class PostgresErrors
{
    public const string UniqueViolation = "23505";

    // Zincirdeki İLK PostgresException bakılır (Java ilk ConstraintViolationException'da durur); ad büyük/küçük harf duyarsız karşılaştırılır
    public static bool IsUniqueViolation(Exception exception, string constraintName)
    {
        for (var cause = exception; cause is not null; cause = cause.InnerException)
        {
            if (cause is PostgresException pg)
            {
                return pg.SqlState == UniqueViolation
                       && string.Equals(constraintName, pg.ConstraintName, StringComparison.OrdinalIgnoreCase);
            }
        }
        return false;
    }
}
