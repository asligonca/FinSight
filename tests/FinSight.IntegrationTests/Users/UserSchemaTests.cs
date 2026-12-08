using FinSight.IntegrationTests.Support;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using UserEntity = FinSight.Modules.User.Entities.User;

namespace FinSight.IntegrationTests.Users;

// Java FinSightApplicationTests.contextLoads: spring.jpa.hibernate.ddl-auto=validate ile User entity'si şemaya karşı doğrulanırdı.
// Burada: User EF modeli <-> migrate edilmiş V1+V4 şeması (SchemaValidator) ve kolon/constraint adları
[Collection(DatabaseCollection.Name)]
public class UserSchemaTests(PostgresTemplateFixture fixture)
{
    [Fact]
    public async Task UserModel_matchesMigratedSchema()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db);
        await using var scope = harness.CreateScope();

        var problems = await SchemaValidator.FindProblemsAsync(scope.ServiceProvider.GetRequiredService<FinSightDbContext>());

        problems.Should().BeEmpty();
    }

    [Fact]
    public async Task UserModel_isActuallyValidated_notVacuouslyEmpty()
    {
        // Model boşsa doğrulama sahte yeşil olurdu: users tablosunun modelde olduğunu ve boş şemada eksik raporlandığını kanıtla
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db);
        await using var scope = harness.CreateScope();

        var problems = await SchemaValidator.FindProblemsAsync(scope.ServiceProvider.GetRequiredService<FinSightDbContext>());

        problems.Should().Equal("Missing table: public.users");
    }

    [Fact]
    public async Task UserModel_usesTheExactColumnAndConstraintNames()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db);
        await using var scope = harness.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FinSightDbContext>();

        var entity = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(UserEntity))!;

        entity.GetTableName().Should().Be("users");
        entity.GetProperties().Select(p => p.GetColumnName()).Should().BeEquivalentTo(
            ["id", "first_name", "last_name", "email", "pending_email", "phone", "birthday", "email_verified", "deleted_at", "created_at", "updated_at"]);
        entity.FindPrimaryKey()!.GetName().Should().Be("pk_users");
        entity.GetIndexes().Select(i => (i.GetDatabaseName(), i.IsUnique)).Should().BeEquivalentTo(
            [("uk_users_email", true), ("uk_users_phone", true)]);
        entity.GetCheckConstraints().Select(c => c.Name).Should().Equal("chk_users_pending_email_differs");

        // Aynı adlar gerçek veritabanında da var (model ve migration aynı şeyi söylüyor)
        var constraints = await db.StringsAsync(
            "SELECT conname FROM pg_constraint WHERE conrelid = 'users'::regclass ORDER BY conname");
        constraints.Should().Equal("chk_users_pending_email_differs", "pk_users", "uk_users_email", "uk_users_phone");
    }

    [Fact]
    public async Task Startup_withUserModule_validatesSchemaOnRealHost()
    {
        // Program + FINSIGHT_SCHEMA_VALIDATE=true: User entity'si gerçek açılışta doğrulanır (Java contextLoads'un karşılığı)
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await using var factory = new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("JWT_SECRET", "dGVzdC1qd3Qtc2VjcmV0LXRlc3Qtand0LXNlY3JldC0xMjM0NTY3OA==");
            b.UseSetting("DB_URL", db.JdbcUrl);
            b.UseSetting("DB_USERNAME", db.Username);
            b.UseSetting("DB_PASSWORD", db.Password);
            b.UseSetting("FINSIGHT_SCHEMA_VALIDATE", "true");
        });

        var response = await factory.CreateClient().GetAsync("/api/health");

        response.IsSuccessStatusCode.Should().BeTrue();
    }
}
