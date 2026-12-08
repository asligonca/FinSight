using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace FinSight.Modules.Auth.Entities;

// V2 şemasının birebir eşlemesi. fk_user_identities_user (users ON DELETE CASCADE) modelde YOK: User entity'si başka modülde ve
// Auth ona bağımlı olamaz (mimari kural); kısıt veritabanında (V2) durur ve entegrasyon testinde doğrulanır.
internal sealed class UserIdentityConfiguration : IEntityTypeConfiguration<UserIdentity>
{
    public void Configure(EntityTypeBuilder<UserIdentity> builder)
    {
        builder.ToTable("user_identities", t =>
        {
            t.HasCheckConstraint("chk_user_identities_provider", "provider IN ('LOCAL', 'GOOGLE', 'APPLE')");
            t.HasCheckConstraint("chk_user_identities_local_password", "provider <> 'LOCAL' OR password_hash IS NOT NULL");
            t.HasCheckConstraint("chk_user_identities_external_puid", "provider = 'LOCAL' OR provider_user_id IS NOT NULL");
        });

        builder.HasKey(i => i.Id).HasName("pk_user_identities");
        builder.Property(i => i.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(i => i.UserId).HasColumnName("user_id").IsRequired();
        // @Enumerated(EnumType.STRING): enum ADI saklanır
        builder.Property(i => i.Provider).HasColumnName("provider").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(i => i.ProviderUserId).HasColumnName("provider_user_id").HasMaxLength(255);
        builder.Property(i => i.PasswordHash).HasColumnName("password_hash").HasMaxLength(255);
        builder.Property(i => i.LastLoginAt).HasColumnName("last_login_at");
        builder.Property(i => i.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(i => new { i.Provider, i.ProviderUserId }).IsUnique().HasDatabaseName("uk_user_identities_provider_puid");
        builder.HasIndex(i => new { i.UserId, i.Provider }).IsUnique().HasDatabaseName("uk_user_identities_user_provider");
    }
}
