using FinSight.Api.Startup;
using FinSight.IntegrationTests.Support;
using FinSight.IntegrationTests.Users;
using FinSight.SharedKernel.Migrations;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using CardEntity = FinSight.Modules.Finance.Entities.Card;

namespace FinSight.IntegrationTests.Finance;

[Collection(DatabaseCollection.Name)]
public class CardSchemaTests(PostgresTemplateFixture fixture)
{
    private const string Debit = """
        INSERT INTO cards(user_id, type, name, bank_name, color, balance)
        VALUES (1, 'DEBIT', 'Vadesiz', 'Ziraat', '#00AA00', 100)
        """;

    private const string Credit = """
        INSERT INTO cards(user_id, type, name, bank_name, last_four, color, credit_limit, available_limit)
        VALUES (1, 'CREDIT', 'Axess', 'Akbank', '1234', '#C8102E', 50000, 32500)
        """;

    private static async Task SeedAsync(TestDatabase db)
    {
        await UserTestSupport.InsertUserAsync(db, "a@example.com");
        await UserTestSupport.InsertUserAsync(db, "b@example.com");
        await db.ExecuteAsync("""
            INSERT INTO categories(user_id, name, type, color, icon) VALUES
                (1,'Market','EXPENSE','#112233','cart'),
                (2,'Market','EXPENSE','#112233','cart');
            INSERT INTO transaction_imports(user_id, file_name, row_count) VALUES (1,'first.csv',1);
            """);
    }

    private static async Task RejectAsync(TestDatabase db, string sql, string constraint, string state = PostgresErrorCodes.CheckViolation)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync(sql));
        error.SqlState.Should().Be(state);
        error.ConstraintName.Should().Be(constraint);
    }

    private static string Card(string columns, string values)
        => "INSERT INTO cards(user_id, name, bank_name, color, " + columns + ") VALUES (1, 'Kart', 'Banka', '#112233', " + values + ")";

    private static string Named(long userId, string name)
        => "INSERT INTO cards(user_id, type, name, bank_name, color, balance) VALUES (" + userId + ", 'DEBIT', '" + name + "', 'Banka', '#112233', 1)";

    [Fact]
    public async Task Migrate_template_createsCardsTableConstraintsAndIndexes()
    {
        await using var db = await fixture.CreateDatabaseAsync();

        (await db.StringsAsync("SELECT conname FROM pg_constraint WHERE conrelid = 'cards'::regclass ORDER BY conname")).Should().Equal(
            "chk_cards_available_limit_finite", "chk_cards_available_limit_range", "chk_cards_balance_finite", "chk_cards_balance_non_negative",
            "chk_cards_bank_name_trimmed", "chk_cards_color", "chk_cards_credit_limit_finite", "chk_cards_credit_limit_positive",
            "chk_cards_last_four", "chk_cards_name_trimmed", "chk_cards_type", "chk_cards_type_amounts",
            "fk_cards_user", "pk_cards", "uk_cards_id_user");
        (await db.StringsAsync("SELECT indexname FROM pg_indexes WHERE tablename = 'cards' ORDER BY 1")).Should().Equal(
            "pk_cards", "uk_cards_id_user", "uk_cards_user_name");
        (await db.ScalarAsync<string>("SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conname = 'fk_transactions_card'"))
            .Should().Be("FOREIGN KEY (card_id, user_id) REFERENCES cards(id, user_id) ON DELETE SET NULL (card_id)");
        (await db.ScalarAsync<string>("SELECT indexdef FROM pg_indexes WHERE indexname = 'idx_transactions_user_card_occurred_on'"))
            .Should().Be("CREATE INDEX idx_transactions_user_card_occurred_on ON public.transactions USING btree (user_id, card_id, occurred_on DESC, id DESC) WHERE (card_id IS NOT NULL)");
    }

    [Fact]
    public async Task CardModel_usesTheExactNamesOfTheSql()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, modelNamespace: null, configure: services =>
            services.AddEntityConfigurations(typeof(CardEntity).Assembly));
        await using var scope = harness.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FinSightDbContext>();
        var card = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(CardEntity))!;

        card.GetTableName().Should().Be("cards");
        card.FindPrimaryKey()!.GetName().Should().Be("pk_cards");
        card.GetProperties().Select(p => p.GetColumnName()).Should().BeEquivalentTo(
            ["id", "user_id", "type", "name", "bank_name", "last_four", "color", "balance", "credit_limit", "available_limit", "amounts_updated_at", "created_at", "updated_at"]);
        (await SchemaValidator.FindProblemsAsync(context)).Should().BeEmpty();
    }

    [Fact]
    public async Task ValidDebitAndCreditCards_areAccepted()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);

        await db.ExecuteAsync(Debit);
        await db.ExecuteAsync(Credit);
        await db.ExecuteAsync(Card("type, balance", "'DEBIT', 0"));

        (await db.ScalarAsync<long>("SELECT count(*) FROM cards WHERE user_id = 1")).Should().Be(3);
    }

    [Theory]
    [InlineData("type, balance", "'PREPAID', 1", "chk_cards_type")]
    [InlineData("type, balance, last_four", "'DEBIT', 1, '123'", "chk_cards_last_four")]
    [InlineData("type, balance, last_four", "'DEBIT', 1, '12a4'", "chk_cards_last_four")]
    [InlineData("type, balance", "'DEBIT', 'NaN'", "chk_cards_balance_finite")]
    [InlineData("type, credit_limit, available_limit", "'CREDIT', 'NaN', 1", "chk_cards_credit_limit_finite")]
    [InlineData("type, credit_limit, available_limit", "'CREDIT', 10, 'NaN'", "chk_cards_available_limit_finite")]
    [InlineData("type", "'DEBIT'", "chk_cards_type_amounts")]
    [InlineData("type, balance, credit_limit", "'DEBIT', 1, 10", "chk_cards_type_amounts")]
    [InlineData("type, credit_limit", "'CREDIT', 10", "chk_cards_type_amounts")]
    [InlineData("type, balance, credit_limit, available_limit", "'CREDIT', 1, 10, 5", "chk_cards_type_amounts")]
    [InlineData("type, balance", "'DEBIT', -0.01", "chk_cards_balance_non_negative")]
    [InlineData("type, credit_limit, available_limit", "'CREDIT', 0, 0", "chk_cards_credit_limit_positive")]
    [InlineData("type, credit_limit, available_limit", "'CREDIT', 10, -1", "chk_cards_available_limit_range")]
    [InlineData("type, credit_limit, available_limit", "'CREDIT', 10, 10.01", "chk_cards_available_limit_range")]
    public async Task InvalidCards_areRejectedByTheNamedConstraint(string columns, string values, string constraint)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);

        await RejectAsync(db, Card(columns, values), constraint);
    }

    [Theory]
    [InlineData("name", "''", "chk_cards_name_trimmed")]
    [InlineData("name", "' Axess'", "chk_cards_name_trimmed")]
    [InlineData("bank_name", "'Akbank '", "chk_cards_bank_name_trimmed")]
    [InlineData("color", "'#c8102e'", "chk_cards_color")]
    [InlineData("color", "'red'", "chk_cards_color")]
    public async Task InvalidTextFields_areRejected(string column, string value, string constraint)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await db.ExecuteAsync(Debit);

        await RejectAsync(db, "UPDATE cards SET " + column + " = " + value, constraint);
    }

    [Theory]
    [InlineData("Axess", "axess")]
    [InlineData("İş Bankası", "iş bankası")]
    public async Task Names_areUniquePerUser_caseAndTurkishInsensitive(string name, string duplicate)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await db.ExecuteAsync(Named(1, name));

        await RejectAsync(db, Named(1, duplicate), "uk_cards_user_name", PostgresErrorCodes.UniqueViolation);
        await db.ExecuteAsync(Named(2, duplicate));
    }

    [Fact]
    public async Task Transaction_cannotUseAnotherUsersCard()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await db.ExecuteAsync("INSERT INTO cards(user_id, type, name, bank_name, color, balance) VALUES (2, 'DEBIT', 'B kartı', 'Banka', '#112233', 1)");

        await RejectAsync(
            db,
            "INSERT INTO transactions(user_id, category_id, type, amount, occurred_on, card_id) VALUES (1, 1, 'EXPENSE', 10, DATE '2026-05-17', 1)",
            "fk_transactions_card",
            PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task ExistingStyleInserts_stillWork_withoutCard()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);

        await db.ExecuteAsync("INSERT INTO transactions(user_id, category_id, type, amount, occurred_on) VALUES (1, 1, 'EXPENSE', 10, DATE '2026-05-17')");

        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions WHERE card_id IS NULL")).Should().Be(1);
    }

    [Fact]
    public async Task DeletingCard_keepsTransactions_andOnlyClearsCardId()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await db.ExecuteAsync(Debit);
        await db.ExecuteAsync("INSERT INTO transactions(user_id, category_id, type, amount, occurred_on, card_id) VALUES (1, 1, 'EXPENSE', 10, DATE '2026-05-17', 1)");

        await db.ExecuteAsync("DELETE FROM cards WHERE id = 1");

        (await db.StringsAsync("SELECT user_id || ':' || coalesce(card_id::text, 'null') FROM transactions")).Should().Equal("1:null");
    }

    [Fact]
    public async Task DeletingUser_cascadesOnlyTheirCards()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await db.ExecuteAsync(Debit);
        await db.ExecuteAsync("INSERT INTO cards(user_id, type, name, bank_name, color, balance) VALUES (2, 'DEBIT', 'B kartı', 'Banka', '#112233', 1)");

        await db.ExecuteAsync("DELETE FROM users WHERE id = 1");

        (await db.StringsAsync("SELECT name FROM cards")).Should().Equal("B kartı");
    }

    [Fact]
    public async Task ImportedTransaction_cardCanBeChanged_withoutOriginTrigger()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await db.ExecuteAsync(Debit);
        await db.ExecuteAsync("""
            INSERT INTO transactions(user_id, category_id, type, amount, occurred_on, source, import_id, import_fingerprint)
            VALUES (1, 1, 'EXPENSE', 20, DATE '2026-05-17', 'IMPORT', 1, repeat('a',64))
            """);

        await db.ExecuteAsync("UPDATE transactions SET card_id = 1");
        await db.ExecuteAsync("UPDATE transactions SET card_id = NULL");

        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions WHERE source = 'IMPORT' AND card_id IS NULL")).Should().Be(1);
    }

    [Fact]
    public async Task Upgrade_from0011_preservesExistingData()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        var scripts = MigrationScript.LoadEmbedded(typeof(StartupDatabase).Assembly);
        var runner = new MigrationRunner(db.ConnectionString);
        await runner.MigrateAsync(scripts.Take(11).ToList());
        await SeedAsync(db);
        await db.ExecuteAsync("INSERT INTO transactions(user_id, category_id, type, amount, occurred_on) VALUES (1, 1, 'EXPENSE', 10, DATE '2026-05-17')");
        var before = await db.StringsAsync("SELECT to_jsonb(t)::text FROM transactions t ORDER BY id");

        (await runner.MigrateAsync(scripts.Take(12).ToList())).Should().Be(new MigrationReport(1, 11));

        var after = await db.StringsAsync("SELECT (to_jsonb(t) - 'card_id')::text FROM transactions t ORDER BY id");
        after.Should().Equal(before);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions WHERE card_id IS NULL")).Should().Be(1);
    }
}
