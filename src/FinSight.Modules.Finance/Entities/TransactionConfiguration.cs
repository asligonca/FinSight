using FinSight.Modules.Finance.Dtos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace FinSight.Modules.Finance.Entities;

internal sealed class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> builder)
    {
        builder.ToTable("transactions", t =>
        {
            t.HasCheckConstraint("chk_transactions_type", "type IN ('INCOME', 'EXPENSE')");
            t.HasCheckConstraint("chk_transactions_amount_positive", "amount > 0");
            t.HasCheckConstraint("chk_transactions_source", "source IN ('MANUAL', 'IMPORT')");
            t.HasCheckConstraint(
                "chk_transactions_import_origin",
                "(source = 'MANUAL' AND import_id IS NULL AND import_fingerprint IS NULL) OR (source = 'IMPORT' AND import_id IS NOT NULL AND import_fingerprint IS NOT NULL)");
        });

        builder.HasKey(t => t.Id).HasName("pk_transactions");
        builder.Property(t => t.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(t => t.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(t => t.CategoryId).HasColumnName("category_id").IsRequired();
        builder.Property(t => t.Type).HasColumnName("type").HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(t => t.Amount).HasColumnName("amount").HasPrecision(14, 2).IsRequired();
        builder.Property(t => t.OccurredOn).HasColumnName("occurred_on").IsRequired();
        builder.Property(t => t.Description).HasColumnName("description").HasMaxLength(FinanceLimits.DescriptionMax);
        builder.Property(t => t.Source).HasColumnName("source").HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(t => t.ImportId).HasColumnName("import_id");
        builder.Property(t => t.ImportFingerprint).HasColumnName("import_fingerprint").HasMaxLength(Transaction.FingerprintMax);
        builder.Property(t => t.CardId).HasColumnName("card_id");
        builder.Property(t => t.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(t => t.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(t => new { t.UserId, t.OccurredOn, t.Id })
            .IsDescending(false, true, true)
            .HasDatabaseName("idx_transactions_user_occurred_on");
        builder.HasIndex(t => new { t.UserId, t.CategoryId }).HasDatabaseName("idx_transactions_user_category");
        builder.HasIndex(t => new { t.UserId, t.ImportFingerprint })
            .IsUnique()
            .HasFilter("import_fingerprint IS NOT NULL")
            .HasDatabaseName("uk_transactions_user_import_fingerprint");
        builder.HasIndex(t => t.ImportId).HasDatabaseName("idx_transactions_import_id");
        builder.HasIndex(t => new { t.UserId, t.CardId, t.OccurredOn, t.Id })
            .IsDescending(false, false, true, true)
            .HasFilter("card_id IS NOT NULL")
            .HasDatabaseName("idx_transactions_user_card_occurred_on");
    }
}
