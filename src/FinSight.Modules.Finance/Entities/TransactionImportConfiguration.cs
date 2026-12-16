using FinSight.Modules.Finance.Dtos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace FinSight.Modules.Finance.Entities;

internal sealed class TransactionImportConfiguration : IEntityTypeConfiguration<TransactionImport>
{
    public void Configure(EntityTypeBuilder<TransactionImport> builder)
    {
        builder.ToTable("transaction_imports", t => t.HasCheckConstraint("chk_transaction_imports_row_count", "row_count > 0"));

        builder.HasKey(i => i.Id).HasName("pk_transaction_imports");
        builder.Property(i => i.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(i => i.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(i => i.FileName).HasColumnName("file_name").HasMaxLength(FinanceLimits.ImportFileNameMax).IsRequired();
        builder.Property(i => i.RowCount).HasColumnName("row_count").IsRequired();
        builder.Property(i => i.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(i => i.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(i => i.UserId).HasDatabaseName("idx_transaction_imports_user_id");
    }
}
