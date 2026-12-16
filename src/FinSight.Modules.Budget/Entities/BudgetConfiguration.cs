using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace FinSight.Modules.Budget.Entities;

internal sealed class BudgetConfiguration : IEntityTypeConfiguration<Budget>
{
    public void Configure(EntityTypeBuilder<Budget> builder)
    {
        builder.ToTable("budgets", t =>
        {
            t.HasCheckConstraint("chk_budgets_category_type", "category_type = 'EXPENSE'");
            t.HasCheckConstraint("chk_budgets_month_first_day", "EXTRACT(DAY FROM month) = 1");
            t.HasCheckConstraint("chk_budgets_amount_positive", "amount > 0");
        });

        builder.HasKey(b => b.Id).HasName("pk_budgets");
        builder.Property(b => b.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(b => b.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(b => b.CategoryId).HasColumnName("category_id").IsRequired();
        builder.Property(b => b.CategoryType).HasColumnName("category_type").HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(b => b.Month).HasColumnName("month").IsRequired();
        builder.Property(b => b.Amount).HasColumnName("amount").HasPrecision(14, 2).IsRequired();
        builder.Property(b => b.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(b => b.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(b => new { b.UserId, b.Month, b.CategoryId }).IsUnique().HasDatabaseName("uk_budgets_user_month_category");
        builder.HasIndex(b => b.CategoryId).HasDatabaseName("idx_budgets_category_id");
    }
}
