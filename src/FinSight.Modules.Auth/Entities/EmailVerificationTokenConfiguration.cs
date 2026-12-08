using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace FinSight.Modules.Auth.Entities;

// V3 şemasının birebir eşlemesi (fk_email_verification_tokens_user için UserIdentityConfiguration'daki nota bak)
internal sealed class EmailVerificationTokenConfiguration : IEntityTypeConfiguration<EmailVerificationToken>
{
    public void Configure(EntityTypeBuilder<EmailVerificationToken> builder)
    {
        builder.ToTable("email_verification_tokens", t =>
            t.HasCheckConstraint("chk_email_verification_tokens_expires", "expires_at > created_at"));

        builder.HasKey(t => t.Id).HasName("pk_email_verification_tokens");
        builder.Property(t => t.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(t => t.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(t => t.Email).HasColumnName("email").HasMaxLength(255).IsRequired();
        builder.Property(t => t.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
        builder.Property(t => t.ExpiresAt).HasColumnName("expires_at").IsRequired();
        builder.Property(t => t.UsedAt).HasColumnName("used_at");
        builder.Property(t => t.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(t => t.TokenHash).IsUnique().HasDatabaseName("uk_email_verification_tokens_token_hash");
        // Kullanıcının kullanılmamış token'ı EN FAZLA 1 (partial unique index)
        builder.HasIndex(t => t.UserId).IsUnique().HasFilter("used_at IS NULL").HasDatabaseName("uk_email_verification_tokens_user_active");
    }
}
