using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace FinSight.Modules.Auth.Entities;

// V5 şemasının birebir eşlemesi (fk_refresh_tokens_user için UserIdentityConfiguration'daki nota bak)
internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens", t =>
            t.HasCheckConstraint("chk_refresh_tokens_expires", "expires_at <= family_expires_at"));

        builder.HasKey(t => t.Id).HasName("pk_refresh_tokens");
        builder.Property(t => t.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(t => t.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(t => t.FamilyId).HasColumnName("family_id").IsRequired();
        builder.Property(t => t.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
        builder.Property(t => t.ExpiresAt).HasColumnName("expires_at").IsRequired();
        builder.Property(t => t.FamilyExpiresAt).HasColumnName("family_expires_at").IsRequired();
        builder.Property(t => t.UsedAt).HasColumnName("used_at");
        builder.Property(t => t.RevokedAt).HasColumnName("revoked_at");
        builder.Property(t => t.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(t => t.TokenHash).IsUnique().HasDatabaseName("uk_refresh_tokens_token_hash");
        builder.HasIndex(t => t.UserId).HasDatabaseName("idx_refresh_tokens_user_id");
        builder.HasIndex(t => t.FamilyId).HasDatabaseName("idx_refresh_tokens_family_id");
    }
}
