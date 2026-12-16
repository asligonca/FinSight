using Npgsql;

namespace FinSight.SharedKernel.Persistence;

public static class PostgresErrors
{
    public const string UniqueViolation = "23505";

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
