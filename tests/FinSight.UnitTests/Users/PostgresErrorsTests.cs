using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FinSight.UnitTests.Users;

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

    [Fact]
    public void IsForeignKeyViolation_matchesConstraintNameCaseInsensitivelyThroughTheChain()
    {
        var exception = new DbUpdateException("save failed", new InvalidOperationException("wrapper", Pg("23503", "FK_TRANSACTIONS_CATEGORY")));

        PostgresErrors.IsForeignKeyViolation(exception, "fk_transactions_category").Should().BeTrue();
    }

    [Fact]
    public void IsForeignKeyViolation_differentConstraint_isFalse()
    {
        PostgresErrors.IsForeignKeyViolation(new DbUpdateException("x", Pg("23503", "fk_transactions_user")), "fk_transactions_category").Should().BeFalse();
    }

    [Fact]
    public void IsForeignKeyViolation_uniqueViolationSqlState_isFalse()
    {
        PostgresErrors.IsForeignKeyViolation(new DbUpdateException("x", Pg("23505", "fk_transactions_category")), "fk_transactions_category").Should().BeFalse();
    }

    [Fact]
    public void IsForeignKeyViolation_noPostgresExceptionInChain_isFalse()
    {
        PostgresErrors.IsForeignKeyViolation(new DbUpdateException("x", new IOException("net")), "fk_transactions_category").Should().BeFalse();
    }

    [Fact]
    public void IsCheckViolation_matchesConstraintNameCaseInsensitivelyThroughTheChain()
    {
        var exception = new DbUpdateException("save failed", new InvalidOperationException("wrapper", Pg("23514", "TRG_TRANSACTIONS_CATEGORY_ACTIVE")));

        PostgresErrors.IsCheckViolation(exception, "trg_transactions_category_active").Should().BeTrue();
    }

    [Fact]
    public void IsCheckViolation_otherSqlStateOrConstraint_isFalse()
    {
        PostgresErrors.IsCheckViolation(new DbUpdateException("x", Pg("23505", "trg_transactions_category_active")), "trg_transactions_category_active").Should().BeFalse();
        PostgresErrors.IsCheckViolation(new DbUpdateException("x", Pg("23514", "chk_transactions_amount_finite")), "trg_transactions_category_active").Should().BeFalse();
    }
}
