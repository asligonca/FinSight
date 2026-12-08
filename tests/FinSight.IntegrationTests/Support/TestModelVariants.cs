using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace FinSight.IntegrationTests.Support.Models.Valid
{
    internal sealed class UserConfiguration : IEntityTypeConfiguration<TestUser>
    {
        public void Configure(EntityTypeBuilder<TestUser> builder) => Variants.MapUsers(builder);
    }

    internal sealed class IdentityConfiguration : IEntityTypeConfiguration<TestIdentity>
    {
        public void Configure(EntityTypeBuilder<TestIdentity> builder) => Variants.MapIdentities(builder);
    }
}

namespace FinSight.IntegrationTests.Support.Models.MissingTable
{
    internal sealed class UserConfiguration : IEntityTypeConfiguration<TestUser>
    {
        public void Configure(EntityTypeBuilder<TestUser> builder) => Variants.MapUsers(builder, b => b.ToTable("users_that_do_not_exist"));
    }
}

namespace FinSight.IntegrationTests.Support.Models.MissingColumn
{
    internal sealed class UserConfiguration : IEntityTypeConfiguration<TestUser>
    {
        public void Configure(EntityTypeBuilder<TestUser> builder) => Variants.MapUsers(builder, b => b.Property(x => x.LastName).HasColumnName("last_name_missing"));
    }
}

namespace FinSight.IntegrationTests.Support.Models.WrongType
{
    internal sealed class UserConfiguration : IEntityTypeConfiguration<TestUser>
    {
        public void Configure(EntityTypeBuilder<TestUser> builder) => Variants.MapUsers(builder, b => b.Property(x => x.FirstName).HasColumnName("first_name").HasColumnType("text"));
    }
}

namespace FinSight.IntegrationTests.Support.Models.WrongLength
{
    internal sealed class UserConfiguration : IEntityTypeConfiguration<TestUser>
    {
        public void Configure(EntityTypeBuilder<TestUser> builder) => Variants.MapUsers(builder, b => b.Property(x => x.FirstName).HasMaxLength(50));
    }
}

namespace FinSight.IntegrationTests.Support.Models.WrongNullability
{
    internal sealed class UserConfiguration : IEntityTypeConfiguration<TestUser>
    {
        public void Configure(EntityTypeBuilder<TestUser> builder) => Variants.MapUsers(builder, b => b.Property(x => x.LastName).IsRequired());
    }
}

namespace FinSight.IntegrationTests.Support.Models.WrongIdentity
{
    internal sealed class UserConfiguration : IEntityTypeConfiguration<TestUser>
    {
        public void Configure(EntityTypeBuilder<TestUser> builder) => Variants.MapUsers(builder, b => b.Property(x => x.Id).UseIdentityByDefaultColumn());
    }
}
