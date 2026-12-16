using Npgsql;

namespace FinSight.SharedKernel.Persistence;

public static class PostgresErrors
{
    public const string UniqueViolation = "23505";

    public const string ForeignKeyViolation = "23503";

    public const string CheckViolation = "23514";

    public static bool IsUniqueViolation(Exception exception, string constraintName)
        => IsViolation(exception, UniqueViolation, constraintName);

    public static bool IsForeignKeyViolation(Exception exception, string constraintName)
        => IsViolation(exception, ForeignKeyViolation, constraintName);

    public static bool IsCheckViolation(Exception exception, string constraintName)
        => IsViolation(exception, CheckViolation, constraintName);

    private static bool IsViolation(Exception exception, string sqlState, string constraintName)
    {
        for (var cause = exception; cause is not null; cause = cause.InnerException)
        {
            if (cause is PostgresException pg)
            {
                return pg.SqlState == sqlState
                       && string.Equals(constraintName, pg.ConstraintName, StringComparison.OrdinalIgnoreCase);
            }
        }
        return false;
    }
}
