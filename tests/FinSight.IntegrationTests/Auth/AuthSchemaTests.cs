using FinSight.IntegrationTests.Support;
using FinSight.Modules.Auth.Entities;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.IntegrationTests.Auth;

// Java contextLoads (ddl-auto=validate) karşılığı: Auth EF modeli <-> migrate edilmiş V2/V3/V5 şeması, ad ve kısıt eşlemesi
[Collection(DatabaseCollection.Name)]
public class AuthSchemaTests(PostgresTemplateFixture fixture)
{
    [Fact]
    public async Task AuthModel_matchesMigratedSchema()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = AuthTestSupport.CreateHarness(db);
        await using var scope = harness.CreateScope();

        var problems = await SchemaValidator.FindProblemsAsync(scope.ServiceProvider.GetRequiredService<FinSightDbContext>());

        problems.Should().BeEmpty();
    }

    [Fact]
    public async Task AuthModel_isActuallyValidated_notVacuouslyEmpty()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await using var harness = AuthTestSupport.CreateHarness(db);
        await using var scope = harness.CreateScope();

        var problems = await SchemaValidator.FindProblemsAsync(scope.ServiceProvider.GetRequiredService<FinSightDbContext>());

        problems.Should().Contain(["Missing table: public.user_identities", "Missing table: public.email_verification_tokens", "Missing table: public.refresh_tokens"]);
    }

    private static IEntityType Entity<T>(FinSightDbContext context) => context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(T))!;

    [Fact]
    public async Task AuthModel_usesTheExactColumnIndexAndCheckNames()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = AuthTestSupport.CreateHarness(db);
        await using var scope = harness.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FinSightDbContext>();

        var identity = Entity<UserIdentity>(context);
        identity.GetTableName().Should().Be("user_identities");
        identity.GetProperties().Select(p => p.GetColumnName()).Should().BeEquivalentTo(
            ["id", "user_id", "provider", "provider_user_id", "password_hash", "last_login_at", "created_at"]);
        identity.FindPrimaryKey()!.GetName().Should().Be("pk_user_identities");
        identity.GetIndexes().Select(i => (i.GetDatabaseName(), i.IsUnique, i.GetFilter())).Should().BeEquivalentTo(
            [("uk_user_identities_provider_puid", true, (string?)null), ("uk_user_identities_user_provider", true, (string?)null)]);
        identity.GetCheckConstraints().Select(c => c.Name).Should().BeEquivalentTo(
            ["chk_user_identities_provider", "chk_user_identities_local_password", "chk_user_identities_external_puid"]);

        var verification = Entity<EmailVerificationToken>(context);
        verification.GetTableName().Should().Be("email_verification_tokens");
        verification.GetProperties().Select(p => p.GetColumnName()).Should().BeEquivalentTo(
            ["id", "user_id", "email", "token_hash", "expires_at", "used_at", "created_at"]);
        verification.FindPrimaryKey()!.GetName().Should().Be("pk_email_verification_tokens");
        verification.GetIndexes().Select(i => (i.GetDatabaseName(), i.IsUnique, i.GetFilter())).Should().BeEquivalentTo(
            [("uk_email_verification_tokens_token_hash", true, (string?)null), ("uk_email_verification_tokens_user_active", true, "used_at IS NULL")]);
        verification.GetCheckConstraints().Select(c => c.Name).Should().Equal("chk_email_verification_tokens_expires");

        var refresh = Entity<RefreshToken>(context);
        refresh.GetTableName().Should().Be("refresh_tokens");
        refresh.GetProperties().Select(p => p.GetColumnName()).Should().BeEquivalentTo(
            ["id", "user_id", "family_id", "token_hash", "expires_at", "family_expires_at", "used_at", "revoked_at", "created_at"]);
        refresh.FindPrimaryKey()!.GetName().Should().Be("pk_refresh_tokens");
        refresh.GetIndexes().Select(i => (i.GetDatabaseName(), i.IsUnique)).Should().BeEquivalentTo(
            [("uk_refresh_tokens_token_hash", true), ("idx_refresh_tokens_user_id", false), ("idx_refresh_tokens_family_id", false)]);
        refresh.GetCheckConstraints().Select(c => c.Name).Should().Equal("chk_refresh_tokens_expires");

        // Modelin adları gerçek veritabanında da var (model ve migration aynı şeyi söylüyor)
        (await db.StringsAsync("SELECT conname FROM pg_constraint WHERE conrelid = 'user_identities'::regclass ORDER BY conname")).Should().Equal(
            "chk_user_identities_external_puid", "chk_user_identities_local_password", "chk_user_identities_provider", "fk_user_identities_user",
            "pk_user_identities", "uk_user_identities_provider_puid", "uk_user_identities_user_provider");
        (await db.StringsAsync("SELECT conname FROM pg_constraint WHERE conrelid = 'email_verification_tokens'::regclass ORDER BY conname")).Should().Equal(
            "chk_email_verification_tokens_expires", "fk_email_verification_tokens_user", "pk_email_verification_tokens", "uk_email_verification_tokens_token_hash");
        (await db.StringsAsync("SELECT conname FROM pg_constraint WHERE conrelid = 'refresh_tokens'::regclass ORDER BY conname")).Should().Equal(
            "chk_refresh_tokens_expires", "fk_refresh_tokens_user", "pk_refresh_tokens", "uk_refresh_tokens_token_hash");
        (await db.StringsAsync(
            "SELECT indexname FROM pg_indexes WHERE tablename IN ('user_identities','email_verification_tokens','refresh_tokens') AND indexname LIKE 'uk\\_%' OR indexname LIKE 'idx\\_%' ORDER BY indexname"))
            .Should().Contain(["idx_refresh_tokens_family_id", "idx_refresh_tokens_user_id", "uk_email_verification_tokens_user_active"]);
    }
}
