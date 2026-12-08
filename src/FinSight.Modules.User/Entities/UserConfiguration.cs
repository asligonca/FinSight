using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace FinSight.Modules.User.Entities;

// V1 + V4 şemasının birebir eşlemesi (kolon/constraint adları açık). ApplyConfigurationsFromAssembly bu internal sınıfı bulur.
internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", t =>
            // V4: bekleyen adres mevcut adresle aynı olamaz (entity de aynı kuralı ArgumentException ile korur)
            t.HasCheckConstraint("chk_users_pending_email_differs", "pending_email IS NULL OR pending_email <> email"));

        builder.HasKey(u => u.Id).HasName("pk_users");
        builder.Property(u => u.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(u => u.FirstName).HasColumnName("first_name").HasMaxLength(100).IsRequired();
        builder.Property(u => u.LastName).HasColumnName("last_name").HasMaxLength(100);
        builder.Property(u => u.Email).HasColumnName("email").HasMaxLength(255).IsRequired();
        builder.Property(u => u.PendingEmail).HasColumnName("pending_email").HasMaxLength(255);
        builder.Property(u => u.Phone).HasColumnName("phone").HasMaxLength(20);
        builder.Property(u => u.Birthday).HasColumnName("birthday");
        builder.Property(u => u.EmailVerified).HasColumnName("email_verified").IsRequired();
        builder.Property(u => u.DeletedAt).HasColumnName("deleted_at");
        builder.Property(u => u.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(u => u.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(u => u.Email).IsUnique().HasDatabaseName("uk_users_email");
        builder.HasIndex(u => u.Phone).IsUnique().HasDatabaseName("uk_users_phone");
    }
}
