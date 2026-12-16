using FinSight.Modules.Finance.Dtos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace FinSight.Modules.Finance.Entities;

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("categories", t =>
        {
            t.HasCheckConstraint("chk_categories_type", "type IN ('INCOME', 'EXPENSE')");
            t.HasCheckConstraint("chk_categories_color", "color ~ '^#[0-9A-F]{6}$'");
            t.HasCheckConstraint("chk_categories_name_not_blank", "btrim(name) <> ''");
        });

        builder.HasKey(c => c.Id).HasName("pk_categories");
        builder.Property(c => c.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(c => c.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(c => c.Name).HasColumnName("name").HasMaxLength(FinanceLimits.NameMax).IsRequired();
        builder.Property(c => c.Type).HasColumnName("type").HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(c => c.Color).HasColumnName("color").HasMaxLength(7).IsRequired();
        builder.Property(c => c.Icon).HasColumnName("icon").HasMaxLength(30).IsRequired();
        builder.Property(c => c.ArchivedAt).HasColumnName("archived_at");
        builder.Property(c => c.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(c => c.UpdatedAt).HasColumnName("updated_at").IsRequired();
        builder.Ignore(c => c.IsArchived);

        builder.HasIndex(c => new { c.Id, c.UserId, c.Type }).IsUnique().HasDatabaseName("uk_categories_id_user_type");
    }
}
