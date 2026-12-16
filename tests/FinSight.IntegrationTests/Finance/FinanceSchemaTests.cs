using FinSight.IntegrationTests.Support;
using FinSight.IntegrationTests.Users;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using CategoryEntity = FinSight.Modules.Finance.Entities.Category;
using TransactionEntity = FinSight.Modules.Finance.Entities.Transaction;
using TransactionImportEntity = FinSight.Modules.Finance.Entities.TransactionImport;

namespace FinSight.IntegrationTests.Finance;

[Collection(DatabaseCollection.Name)]
public class FinanceSchemaTests(PostgresTemplateFixture fixture)
{
    private static TestHarness CreateHarness(TestDatabase db)
        => TestHarness.Create(db, modelNamespace: null, configure: services =>
            services.AddEntityConfigurations(typeof(CategoryEntity).Assembly));

    private static Task<long> InsertCategoryAsync(TestDatabase db, long userId, string name = "Market", string type = "EXPENSE", string color = "#F57C00", DateTimeOffset? archivedAt = null)
        => db.ScalarAsync<long>(
            "INSERT INTO categories (user_id, name, type, color, icon, archived_at) VALUES (@u, @n, @t, @c, 'cart', @a) RETURNING id",
            ("u", userId), ("n", name), ("t", type), ("c", color), ("a", (object?)archivedAt ?? DBNull.Value));

    private static Task InsertTransactionAsync(TestDatabase db, long userId, long categoryId, string type = "EXPENSE", decimal amount = 10.50m)
        => db.ExecuteAsync(
            "INSERT INTO transactions (user_id, category_id, type, amount, occurred_on) VALUES (@u, @c, @t, @a, DATE '2026-05-17')",
            ("u", userId), ("c", categoryId), ("t", type), ("a", amount));

    private static async Task<string?> ConstraintOfAsync(Func<Task> action)
    {
        var exception = (await action.Should().ThrowAsync<PostgresException>()).Which;
        return exception.ConstraintName;
    }

    [Fact]
    public async Task Migrate_template_createsFinanceTablesAndConstraints()
    {
        await using var db = await fixture.CreateDatabaseAsync();

        (await db.StringsAsync("SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_name IN ('categories', 'transactions', 'transaction_imports') ORDER BY 1"))
            .Should().Equal("categories", "transaction_imports", "transactions");
        (await db.StringsAsync("SELECT conname FROM pg_constraint WHERE conrelid = 'categories'::regclass ORDER BY conname")).Should().Equal(
            "chk_categories_color", "chk_categories_name_not_blank", "chk_categories_name_trimmed", "chk_categories_type", "fk_categories_user", "pk_categories", "uk_categories_id_user_type");
        (await db.StringsAsync("SELECT conname FROM pg_constraint WHERE conrelid = 'transactions'::regclass ORDER BY conname")).Should().Equal(
            "chk_transactions_amount_finite", "chk_transactions_amount_positive", "chk_transactions_import_origin", "chk_transactions_source", "chk_transactions_type",
            "fk_transactions_card", "fk_transactions_category", "fk_transactions_import", "fk_transactions_user", "pk_transactions");
        (await db.StringsAsync("SELECT conname FROM pg_constraint WHERE conrelid = 'transaction_imports'::regclass ORDER BY conname")).Should().Equal(
            "chk_transaction_imports_file_name_not_blank", "chk_transaction_imports_row_count", "fk_transaction_imports_user",
            "pk_transaction_imports", "uk_transaction_imports_id_user");
        (await db.StringsAsync("SELECT indexname FROM pg_indexes WHERE tablename IN ('categories', 'transactions', 'transaction_imports') ORDER BY 1")).Should().Equal(
            "idx_transaction_imports_user_id", "idx_transactions_import_id", "idx_transactions_user_card_occurred_on", "idx_transactions_user_category", "idx_transactions_user_occurred_on",
            "pk_categories", "pk_transaction_imports", "pk_transactions",
            "uk_categories_id_user_type", "uk_categories_user_type_name", "uk_transaction_imports_id_user", "uk_transactions_user_import_fingerprint");
        (await db.ScalarAsync<string>("SELECT indexdef FROM pg_indexes WHERE indexname = 'uk_categories_user_type_name'"))
            .Should().Be("CREATE UNIQUE INDEX uk_categories_user_type_name ON public.categories USING btree (user_id, type, lower(replace((name)::text, 'İ'::text, 'i'::text))) WHERE (archived_at IS NULL)");
        (await db.ScalarAsync<string>("SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conname = 'fk_transactions_import'"))
            .Should().Be("FOREIGN KEY (import_id, user_id) REFERENCES transaction_imports(id, user_id) ON DELETE CASCADE");
        (await db.ScalarAsync<string>("SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conname = 'fk_transactions_category'"))
            .Should().Be("FOREIGN KEY (category_id, user_id, type) REFERENCES categories(id, user_id, type)");
    }

    [Fact]
    public async Task FinanceModel_matchesMigratedSchema()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db);
        await using var scope = harness.CreateScope();

        var problems = await SchemaValidator.FindProblemsAsync(scope.ServiceProvider.GetRequiredService<FinSightDbContext>());

        problems.Should().BeEmpty();
    }

    [Fact]
    public async Task FinanceModel_usesTheExactNamesOfTheSql()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db);
        await using var scope = harness.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<FinSightDbContext>().GetService<IDesignTimeModel>().Model;

        var category = model.FindEntityType(typeof(CategoryEntity))!;
        var transaction = model.FindEntityType(typeof(TransactionEntity))!;
        var import = model.FindEntityType(typeof(TransactionImportEntity))!;

        category.GetTableName().Should().Be("categories");
        category.FindPrimaryKey()!.GetName().Should().Be("pk_categories");
        category.GetProperties().Select(p => p.GetColumnName()).Should().BeEquivalentTo(
            ["id", "user_id", "name", "type", "color", "icon", "archived_at", "created_at", "updated_at"]);
        category.GetIndexes().Select(i => (i.GetDatabaseName(), i.IsUnique)).Should().BeEquivalentTo([("uk_categories_id_user_type", true)]);
        category.GetCheckConstraints().Select(c => c.Name).Should().BeEquivalentTo(
            ["chk_categories_type", "chk_categories_color", "chk_categories_name_not_blank"]);
        transaction.GetTableName().Should().Be("transactions");
        transaction.FindPrimaryKey()!.GetName().Should().Be("pk_transactions");
        transaction.GetProperties().Select(p => p.GetColumnName()).Should().BeEquivalentTo(
            ["id", "user_id", "category_id", "type", "amount", "occurred_on", "description", "source", "import_id", "import_fingerprint", "card_id", "created_at", "updated_at"]);
        transaction.GetIndexes().Select(i => i.GetDatabaseName()).Should().BeEquivalentTo(
            ["idx_transactions_user_occurred_on", "idx_transactions_user_category", "uk_transactions_user_import_fingerprint", "idx_transactions_import_id", "idx_transactions_user_card_occurred_on"]);
        transaction.GetCheckConstraints().Select(c => c.Name).Should().BeEquivalentTo(
            ["chk_transactions_type", "chk_transactions_amount_positive", "chk_transactions_source", "chk_transactions_import_origin"]);
        import.GetTableName().Should().Be("transaction_imports");
        import.FindPrimaryKey()!.GetName().Should().Be("pk_transaction_imports");
        import.GetProperties().Select(p => p.GetColumnName()).Should().BeEquivalentTo(
            ["id", "user_id", "file_name", "row_count", "created_at", "updated_at"]);
        import.GetIndexes().Select(i => i.GetDatabaseName()).Should().BeEquivalentTo(["idx_transaction_imports_user_id"]);
        import.GetCheckConstraints().Select(c => c.Name).Should().BeEquivalentTo(["chk_transaction_imports_row_count"]);
    }

    [Theory]
    [InlineData("INCOME")]
    [InlineData("EXPENSE")]
    public async Task InsertCategory_validType_isAccepted(string type)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");

        var id = await InsertCategoryAsync(db, userId, type: type);

        id.Should().BePositive();
    }

    [Theory]
    [InlineData("TRANSFER")]
    [InlineData("income")]
    [InlineData("")]
    public async Task InsertCategory_invalidType_violatesTypeCheck(string type)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");

        var constraint = await ConstraintOfAsync(() => InsertCategoryAsync(db, userId, type: type));

        constraint.Should().Be("chk_categories_type");
    }

    [Theory]
    [InlineData("#f57c00")]
    [InlineData("F57C00")]
    [InlineData("#F57C0")]
    [InlineData("#GGGGGG")]
    [InlineData("")]
    public async Task InsertCategory_invalidColor_violatesColorCheck(string color)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");

        var constraint = await ConstraintOfAsync(() => InsertCategoryAsync(db, userId, color: color));

        constraint.Should().Be("chk_categories_color");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task InsertCategory_blankName_violatesNameCheck(string name)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");

        var constraint = await ConstraintOfAsync(() => InsertCategoryAsync(db, userId, name: name));

        constraint.Should().Be("chk_categories_name_not_blank");
    }

    [Fact]
    public async Task InsertCategory_duplicateActiveNameIgnoringCase_violatesUniqueIndex()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        await InsertCategoryAsync(db, userId, name: "Market");

        var constraint = await ConstraintOfAsync(() => InsertCategoryAsync(db, userId, name: "MARKET"));

        constraint.Should().Be("uk_categories_user_type_name");
    }

    [Fact]
    public async Task InsertCategory_duplicateNameWhileOtherIsArchived_isAccepted()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        await InsertCategoryAsync(db, userId, name: "Market", archivedAt: DateTimeOffset.UtcNow);

        var id = await InsertCategoryAsync(db, userId, name: "market");

        id.Should().BePositive();
    }

    [Fact]
    public async Task InsertCategory_sameNameInOtherTypeOrOtherUser_isAccepted()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var first = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var second = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        await InsertCategoryAsync(db, first, name: "Diğer", type: "EXPENSE");

        var otherType = await InsertCategoryAsync(db, first, name: "Diğer", type: "INCOME");
        var otherUser = await InsertCategoryAsync(db, second, name: "Diğer", type: "EXPENSE");

        otherType.Should().BePositive();
        otherUser.Should().BePositive();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task InsertTransaction_nonPositiveAmount_violatesAmountCheck(int amount)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var categoryId = await InsertCategoryAsync(db, userId);

        var constraint = await ConstraintOfAsync(() => InsertTransactionAsync(db, userId, categoryId, amount: amount));

        constraint.Should().Be("chk_transactions_amount_positive");
    }

    [Fact]
    public async Task InsertTransaction_invalidType_violatesTypeCheck()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var categoryId = await InsertCategoryAsync(db, userId);

        var constraint = await ConstraintOfAsync(() => InsertTransactionAsync(db, userId, categoryId, type: "TRANSFER"));

        constraint.Should().Be("chk_transactions_type");
    }

    [Fact]
    public async Task InsertTransaction_matchingCategory_isAccepted()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var categoryId = await InsertCategoryAsync(db, userId, type: "EXPENSE");

        await InsertTransactionAsync(db, userId, categoryId, type: "EXPENSE", amount: 1234.56m);

        (await db.ScalarAsync<decimal>("SELECT amount FROM transactions")).Should().Be(1234.56m);
    }

    [Fact]
    public async Task InsertTransaction_typeDiffersFromCategory_violatesCategoryForeignKey()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var categoryId = await InsertCategoryAsync(db, userId, type: "INCOME");

        var constraint = await ConstraintOfAsync(() => InsertTransactionAsync(db, userId, categoryId, type: "EXPENSE"));

        constraint.Should().Be("fk_transactions_category");
    }

    [Fact]
    public async Task InsertTransaction_categoryOfAnotherUser_violatesCategoryForeignKey()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var owner = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var other = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        var categoryId = await InsertCategoryAsync(db, owner);

        var constraint = await ConstraintOfAsync(() => InsertTransactionAsync(db, other, categoryId));

        constraint.Should().Be("fk_transactions_category");
    }

    [Fact]
    public async Task UpdateTransaction_toCategoryOfDifferentType_violatesCategoryForeignKey()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var expense = await InsertCategoryAsync(db, userId, name: "Market", type: "EXPENSE");
        var income = await InsertCategoryAsync(db, userId, name: "Maaş", type: "INCOME");
        await InsertTransactionAsync(db, userId, expense);

        var constraint = await ConstraintOfAsync(() => db.ExecuteAsync("UPDATE transactions SET category_id = @c", ("c", income)));

        constraint.Should().Be("fk_transactions_category");
    }

    private static Task<long> InsertImportAsync(TestDatabase db, long userId, int rowCount = 1)
        => db.ScalarAsync<long>(
            "INSERT INTO transaction_imports (user_id, file_name, row_count) VALUES (@u, 'ekstre.csv', @r) RETURNING id",
            ("u", userId), ("r", rowCount));

    private static Task InsertImportedTransactionAsync(TestDatabase db, long userId, long categoryId, long importId, string fingerprint)
        => db.ExecuteAsync(
            "INSERT INTO transactions (user_id, category_id, type, amount, occurred_on, source, import_id, import_fingerprint) VALUES (@u, @c, 'EXPENSE', 10, DATE '2026-05-17', 'IMPORT', @i, @f)",
            ("u", userId), ("c", categoryId), ("i", importId), ("f", fingerprint));

    [Fact]
    public async Task InsertTransaction_withoutSource_defaultsToManual()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var categoryId = await InsertCategoryAsync(db, userId);

        await InsertTransactionAsync(db, userId, categoryId);

        (await db.ScalarAsync<string>("SELECT source FROM transactions")).Should().Be("MANUAL");
    }

    [Fact]
    public async Task InsertImport_nonPositiveRowCount_violatesRowCountCheck()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");

        var constraint = await ConstraintOfAsync(() => InsertImportAsync(db, userId, 0));

        constraint.Should().Be("chk_transaction_imports_row_count");
    }

    [Fact]
    public async Task InsertTransaction_unknownSource_violatesSourceCheck()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var categoryId = await InsertCategoryAsync(db, userId);

        var constraint = await ConstraintOfAsync(() => db.ExecuteAsync(
            "INSERT INTO transactions (user_id, category_id, type, amount, occurred_on, source) VALUES (@u, @c, 'EXPENSE', 10, DATE '2026-05-17', 'BOT')",
            ("u", userId), ("c", categoryId)));

        constraint.Should().BeOneOf("chk_transactions_source", "chk_transactions_import_origin");
    }

    [Fact]
    public async Task InsertTransaction_importSourceWithoutImport_violatesOriginCheck()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var categoryId = await InsertCategoryAsync(db, userId);

        var constraint = await ConstraintOfAsync(() => db.ExecuteAsync(
            "INSERT INTO transactions (user_id, category_id, type, amount, occurred_on, source) VALUES (@u, @c, 'EXPENSE', 10, DATE '2026-05-17', 'IMPORT')",
            ("u", userId), ("c", categoryId)));

        constraint.Should().Be("chk_transactions_import_origin");
    }

    [Fact]
    public async Task InsertTransaction_manualSourceWithFingerprint_violatesOriginCheck()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var categoryId = await InsertCategoryAsync(db, userId);

        var constraint = await ConstraintOfAsync(() => db.ExecuteAsync(
            "INSERT INTO transactions (user_id, category_id, type, amount, occurred_on, import_fingerprint) VALUES (@u, @c, 'EXPENSE', 10, DATE '2026-05-17', 'abc')",
            ("u", userId), ("c", categoryId)));

        constraint.Should().Be("chk_transactions_import_origin");
    }

    [Fact]
    public async Task InsertTransaction_sameFingerprintForSameUser_violatesUniqueIndex_butOtherUserIsAllowed()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var other = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        var categoryId = await InsertCategoryAsync(db, userId);
        var otherCategory = await InsertCategoryAsync(db, other);
        var importId = await InsertImportAsync(db, userId, 2);
        var otherImport = await InsertImportAsync(db, other);
        await InsertImportedTransactionAsync(db, userId, categoryId, importId, "fp-1");

        var duplicate = await ConstraintOfAsync(() => InsertImportedTransactionAsync(db, userId, categoryId, importId, "fp-1"));
        await InsertImportedTransactionAsync(db, other, otherCategory, otherImport, "fp-1");

        duplicate.Should().Be("uk_transactions_user_import_fingerprint");
    }

    [Fact]
    public async Task DeleteImport_cascadesOnlyItsOwnTransactions()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var categoryId = await InsertCategoryAsync(db, userId);
        var importId = await InsertImportAsync(db, userId, 2);
        var keepImport = await InsertImportAsync(db, userId);
        await InsertImportedTransactionAsync(db, userId, categoryId, importId, "fp-1");
        await InsertImportedTransactionAsync(db, userId, categoryId, importId, "fp-2");
        await InsertImportedTransactionAsync(db, userId, categoryId, keepImport, "fp-3");
        await InsertTransactionAsync(db, userId, categoryId);

        await db.ExecuteAsync("DELETE FROM transaction_imports WHERE id = @i", ("i", importId));

        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions")).Should().Be(2);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions WHERE import_id = @i", ("i", keepImport))).Should().Be(1);
    }

    [Fact]
    public async Task DeleteUser_withImports_cascadesImportsAndTheirTransactions()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var keeper = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        var categoryId = await InsertCategoryAsync(db, userId);
        var keeperCategory = await InsertCategoryAsync(db, keeper);
        var importId = await InsertImportAsync(db, userId);
        var keeperImport = await InsertImportAsync(db, keeper);
        await InsertImportedTransactionAsync(db, userId, categoryId, importId, "fp-1");
        await InsertImportedTransactionAsync(db, keeper, keeperCategory, keeperImport, "fp-1");

        await db.ExecuteAsync("DELETE FROM users WHERE id = @id", ("id", userId));

        (await db.ScalarAsync<long>("SELECT count(*) FROM transaction_imports WHERE user_id = @id", ("id", userId))).Should().Be(0);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions WHERE user_id = @id", ("id", userId))).Should().Be(0);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transaction_imports WHERE user_id = @id", ("id", keeper))).Should().Be(1);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions WHERE user_id = @id", ("id", keeper))).Should().Be(1);
    }

    [Fact]
    public async Task DeleteUser_withCategoriesAndTransactions_cascadesBoth()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var keeper = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        var categoryId = await InsertCategoryAsync(db, userId);
        var keeperCategory = await InsertCategoryAsync(db, keeper);
        await InsertTransactionAsync(db, userId, categoryId);
        await InsertTransactionAsync(db, keeper, keeperCategory);

        await db.ExecuteAsync("DELETE FROM users WHERE id = @id", ("id", userId));

        (await db.ScalarAsync<long>("SELECT count(*) FROM categories WHERE user_id = @id", ("id", userId))).Should().Be(0);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions WHERE user_id = @id", ("id", userId))).Should().Be(0);
        (await db.ScalarAsync<long>("SELECT count(*) FROM categories WHERE user_id = @id", ("id", keeper))).Should().Be(1);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions WHERE user_id = @id", ("id", keeper))).Should().Be(1);
    }

    [Fact]
    public async Task DeleteCategory_withTransactions_violatesCategoryForeignKey()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var categoryId = await InsertCategoryAsync(db, userId);
        await InsertTransactionAsync(db, userId, categoryId);

        var delete = () => db.ExecuteAsync("DELETE FROM categories WHERE id = @id", ("id", categoryId));

        var exception = (await delete.Should().ThrowAsync<PostgresException>()).Which;

        exception.SqlState.Should().Be(PostgresErrors.ForeignKeyViolation);
        PostgresErrors.IsForeignKeyViolation(exception, "fk_transactions_category").Should().BeTrue();
    }

    [Fact]
    public async Task DeleteCategory_withoutTransactions_succeeds()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var categoryId = await InsertCategoryAsync(db, userId);

        var deleted = await db.ExecuteAsync("DELETE FROM categories WHERE id = @id", ("id", categoryId));

        deleted.Should().Be(1);
    }

    [Fact]
    public async Task Startup_withFinanceModule_validatesSchemaOnRealHost()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await using var factory = new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("JWT_SECRET", "dGVzdC1qd3Qtc2VjcmV0LXRlc3Qtand0LXNlY3JldC0xMjM0NTY3OA==");
            b.UseSetting("DB_URL", db.DatabaseUrl);
            b.UseSetting("DB_USERNAME", db.Username);
            b.UseSetting("DB_PASSWORD", db.Password);
            b.UseSetting("FINSIGHT_SCHEMA_VALIDATE", "true");
        });

        var response = await factory.CreateClient().GetAsync("/api/health");

        response.IsSuccessStatusCode.Should().BeTrue();
    }
}
