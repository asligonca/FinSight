using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FinSight.UnitTests.Users;

// Java isUniqueViolation: zincirdeki kısıt ihlalinin ADINA bakar
public class PostgresErrorsTests
{
    private static PostgresException Pg(string sqlState, string? constraint)
        => new("msg", "ERROR", "ERROR", sqlState, constraintName: constraint);

    [Fact]
    public void IsUniqueViolation_matchesConstraintNameCaseInsensitivelyThroughTheChain()
    {
        var exception = new DbUpdateException("save failed", new InvalidOperationException("wrapper", Pg("23505", "UK_USERS_PHONE")));

        PostgresErrors.IsUniqueViolation(exception, "uk_users_phone").Should().BeTrue();
    }

    [Fact]
    public void IsUniqueViolation_differentConstraint_isFalse()
    {
        PostgresErrors.IsUniqueViolation(new DbUpdateException("x", Pg("23505", "uk_users_email")), "uk_users_phone").Should().BeFalse();
    }

    [Fact]
    public void IsUniqueViolation_otherSqlState_isFalse()
    {
        PostgresErrors.IsUniqueViolation(new DbUpdateException("x", Pg("23503", "uk_users_phone")), "uk_users_phone").Should().BeFalse();
    }

    [Fact]
    public void IsUniqueViolation_noPostgresExceptionInChain_isFalse()
    {
        PostgresErrors.IsUniqueViolation(new DbUpdateException("x", new IOException("net")), "uk_users_phone").Should().BeFalse();
        PostgresErrors.IsUniqueViolation(new InvalidOperationException("x"), "uk_users_phone").Should().BeFalse();
    }
}
