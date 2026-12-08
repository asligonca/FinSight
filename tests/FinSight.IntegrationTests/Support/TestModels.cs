using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

// Test amaçlı entity eşlemeleri V1-V5 tablolarının üstünde. Yapılandırma sınıfları BİLEREK `internal` (modül entity'leri gibi);
// ApplyConfigurationsFromAssembly'nin internal tipleri bulduğu da böylece sınanır. Her ad alanı ayrı bir "model varyantı"dır.
namespace FinSight.IntegrationTests.Support.Models;

public sealed class TestUser
{
    public long Id { get; set; }
    public string FirstName { get; set; } = "";
    public string? LastName { get; set; }
    public string Email { get; set; } = "";
    public string? PendingEmail { get; set; }
    public string? Phone { get; set; }
    public DateOnly? Birthday { get; set; }
    public bool EmailVerified { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class TestIdentity
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string Provider { get; set; } = "";
    public string? ProviderUserId { get; set; }
    public string? PasswordHash { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public static class Variants
{
    public static Func<Type, bool> Only(string @namespace) => t => t.Namespace == @namespace;

    public const string Valid = "FinSight.IntegrationTests.Support.Models.Valid";
    public const string MissingTable = "FinSight.IntegrationTests.Support.Models.MissingTable";
    public const string MissingColumn = "FinSight.IntegrationTests.Support.Models.MissingColumn";
    public const string WrongType = "FinSight.IntegrationTests.Support.Models.WrongType";
    public const string WrongLength = "FinSight.IntegrationTests.Support.Models.WrongLength";
    public const string WrongNullability = "FinSight.IntegrationTests.Support.Models.WrongNullability";
    public const string WrongIdentity = "FinSight.IntegrationTests.Support.Models.WrongIdentity";

    public static void MapUsers(EntityTypeBuilder<TestUser> b, Action<EntityTypeBuilder<TestUser>>? tweak = null)
    {
        b.ToTable("users");
        b.HasKey(x => x.Id).HasName("pk_users");
        b.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(x => x.FirstName).HasColumnName("first_name").HasMaxLength(100).IsRequired();
        b.Property(x => x.LastName).HasColumnName("last_name").HasMaxLength(100);
        b.Property(x => x.Email).HasColumnName("email").HasMaxLength(255).IsRequired();
        b.Property(x => x.PendingEmail).HasColumnName("pending_email").HasMaxLength(255);
        b.Property(x => x.Phone).HasColumnName("phone").HasMaxLength(20);
        b.Property(x => x.Birthday).HasColumnName("birthday");
        b.Property(x => x.EmailVerified).HasColumnName("email_verified");
        b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        b.Property(x => x.CreatedAt).HasColumnName("created_at");
        b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        tweak?.Invoke(b);
    }

    public static void MapIdentities(EntityTypeBuilder<TestIdentity> b)
    {
        b.ToTable("user_identities");
        b.HasKey(x => x.Id).HasName("pk_user_identities");
        b.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(x => x.UserId).HasColumnName("user_id");
        b.Property(x => x.Provider).HasColumnName("provider").HasMaxLength(20).IsRequired();
        b.Property(x => x.ProviderUserId).HasColumnName("provider_user_id").HasMaxLength(255);
        b.Property(x => x.PasswordHash).HasColumnName("password_hash").HasMaxLength(255);
        b.Property(x => x.LastLoginAt).HasColumnName("last_login_at");
        b.Property(x => x.CreatedAt).HasColumnName("created_at");
    }
}

public static class RegistryExtensions
{
    public static ModelAssemblyRegistry AddVariant(this ModelAssemblyRegistry registry, string @namespace)
    {
        registry.Add(typeof(RegistryExtensions).Assembly, Variants.Only(@namespace));
        return registry;
    }
}
