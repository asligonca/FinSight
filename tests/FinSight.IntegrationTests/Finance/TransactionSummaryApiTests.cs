using System.Net;
using System.Text.Json;
using FinSight.IntegrationTests.Support;
using FinSight.IntegrationTests.Users;
using FinSight.Modules.Auth.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.IntegrationTests.Finance;

[Collection(DatabaseCollection.Name)]
public class TransactionSummaryApiTests(PostgresTemplateFixture fixture)
{
    private static WebApplicationFactory<Program> Factory(TestDatabase db) => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseSetting("JWT_SECRET", "dGVzdC1qd3Qtc2VjcmV0LXRlc3Qtand0LXNlY3JldC0xMjM0NTY3OA==");
        b.UseSetting("DB_URL", db.DatabaseUrl);
        b.UseSetting("DB_USERNAME", db.Username);
        b.UseSetting("DB_PASSWORD", db.Password);
        b.UseSetting("FINSIGHT_SCHEMA_VALIDATE", "true");
    });

    private static HttpRequestMessage Request(WebApplicationFactory<Program> factory, string url, long userId)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        var token = factory.Services.GetRequiredService<IJwtService>().GenerateAccessToken(userId, true);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
        return request;
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private static Task<long> InsertCategoryAsync(TestDatabase db, long userId, string name, string type = "EXPENSE", bool archived = false, string color = "#F57C00", string icon = "cart")
        => db.ScalarAsync<long>(
            "INSERT INTO categories (user_id, name, type, color, icon, archived_at) VALUES (@u, @n, @t, @c, @i, CASE WHEN @a THEN now() ELSE NULL END) RETURNING id",
            ("u", userId), ("n", name), ("t", type), ("c", color), ("i", icon), ("a", archived));

    private static Task<long> InsertTransactionAsync(TestDatabase db, long userId, long categoryId, string date, decimal amount = 10m, string type = "EXPENSE")
        => db.ScalarAsync<long>(
            "INSERT INTO transactions (user_id, category_id, type, amount, occurred_on) VALUES (@u, @c, @t, @a, @d::date) RETURNING id",
            ("u", userId), ("c", categoryId), ("t", type), ("a", amount), ("d", date));

    private async Task<(TestDatabase Db, long UserId, long Expense, long Income)> SeedAsync()
    {
        var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var expense = await InsertCategoryAsync(db, userId, "Market");
        var income = await InsertCategoryAsync(db, userId, "Maaş", "INCOME", color: "#2E7D32", icon: "wallet");
        return (db, userId, expense, income);
    }

    private static async Task<JsonElement> SummaryAsync(WebApplicationFactory<Program> factory, long userId, string month)
    {
        var response = await factory.CreateClient().SendAsync(Request(factory, "/api/transactions/summary?month=" + month, userId));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await JsonOf(response);
    }

    [Fact]
    public async Task EmptyMonth_returnsZerosAndNoCategories()
    {
        var (db, userId, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var body = await SummaryAsync(factory, userId, "2026-05");

        body.GetProperty("month").GetString().Should().Be("2026-05");
        body.GetProperty("income").GetDecimal().Should().Be(0m);
        body.GetProperty("expense").GetDecimal().Should().Be(0m);
        body.GetProperty("balance").GetDecimal().Should().Be(0m);
        body.GetProperty("transactionCount").GetInt32().Should().Be(0);
        body.GetProperty("byCategory").GetArrayLength().Should().Be(0);
        body.GetProperty("previousMonth").GetProperty("income").GetDecimal().Should().Be(0m);
        body.GetProperty("previousMonth").GetProperty("expense").GetDecimal().Should().Be(0m);
    }

    [Fact]
    public async Task OnlyIncome_balanceIsPositiveAndShareIsFull()
    {
        var (db, userId, _, income) = await SeedAsync();
        await using var _db = db;
        await InsertTransactionAsync(db, userId, income, "2026-05-01", 1000m, "INCOME");
        await InsertTransactionAsync(db, userId, income, "2026-05-20", 500.25m, "INCOME");
        await using var factory = Factory(db);

        var body = await SummaryAsync(factory, userId, "2026-05");

        body.GetProperty("income").GetDecimal().Should().Be(1500.25m);
        body.GetProperty("expense").GetDecimal().Should().Be(0m);
        body.GetProperty("balance").GetDecimal().Should().Be(1500.25m);
        body.GetProperty("transactionCount").GetInt32().Should().Be(2);
        var category = body.GetProperty("byCategory")[0];
        body.GetProperty("byCategory").GetArrayLength().Should().Be(1);
        category.GetProperty("categoryId").GetInt64().Should().Be(income);
        category.GetProperty("name").GetString().Should().Be("Maaş");
        category.GetProperty("color").GetString().Should().Be("#2E7D32");
        category.GetProperty("icon").GetString().Should().Be("wallet");
        category.GetProperty("type").GetString().Should().Be("INCOME");
        category.GetProperty("total").GetDecimal().Should().Be(1500.25m);
        category.GetProperty("count").GetInt32().Should().Be(2);
        category.GetProperty("share").GetDecimal().Should().Be(100.0m);
    }

    [Fact]
    public async Task OnlyExpense_balanceIsNegative()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        await InsertTransactionAsync(db, userId, expense, "2026-05-10", 40m);
        await InsertTransactionAsync(db, userId, expense, "2026-05-11", 60.5m);
        await using var factory = Factory(db);

        var body = await SummaryAsync(factory, userId, "2026-05");

        body.GetProperty("income").GetDecimal().Should().Be(0m);
        body.GetProperty("expense").GetDecimal().Should().Be(100.5m);
        body.GetProperty("balance").GetDecimal().Should().Be(-100.5m);
        body.GetProperty("byCategory")[0].GetProperty("share").GetDecimal().Should().Be(100.0m);
    }

    [Fact]
    public async Task Mixed_ordersIncomeFirstAndSharesSumToOneHundredPerType()
    {
        var (db, userId, market, salary) = await SeedAsync();
        await using var _db = db;
        var rent = await InsertCategoryAsync(db, userId, "Kira");
        var tea = await InsertCategoryAsync(db, userId, "Çay");
        var bonus = await InsertCategoryAsync(db, userId, "İkramiye", "INCOME");
        var extra = await InsertCategoryAsync(db, userId, "Ek iş", "INCOME");
        await InsertTransactionAsync(db, userId, market, "2026-05-02", 10m);
        await InsertTransactionAsync(db, userId, rent, "2026-05-03", 10m);
        await InsertTransactionAsync(db, userId, tea, "2026-05-04", 10m);
        await InsertTransactionAsync(db, userId, salary, "2026-05-01", 3000m, "INCOME");
        await InsertTransactionAsync(db, userId, bonus, "2026-05-05", 1000m, "INCOME");
        await InsertTransactionAsync(db, userId, extra, "2026-05-06", 1000m, "INCOME");
        await using var factory = Factory(db);

        var body = await SummaryAsync(factory, userId, "2026-05");

        body.GetProperty("income").GetDecimal().Should().Be(5000m);
        body.GetProperty("expense").GetDecimal().Should().Be(30m);
        body.GetProperty("balance").GetDecimal().Should().Be(4970m);
        body.GetProperty("transactionCount").GetInt32().Should().Be(6);
        var items = body.GetProperty("byCategory").EnumerateArray().ToList();
        items.Select(i => i.GetProperty("type").GetString()).Should().Equal("INCOME", "INCOME", "INCOME", "EXPENSE", "EXPENSE", "EXPENSE");
        items.Select(i => i.GetProperty("categoryId").GetInt64()).Should().Equal(salary, extra, bonus, tea, rent, market);
        items.Where(i => i.GetProperty("type").GetString() == "INCOME").Sum(i => i.GetProperty("share").GetDecimal()).Should().Be(100.0m);
        items.Where(i => i.GetProperty("type").GetString() == "EXPENSE").Sum(i => i.GetProperty("share").GetDecimal()).Should().Be(100.0m);
        items[0].GetProperty("share").GetDecimal().Should().Be(60.0m);
        items[3].GetProperty("share").GetDecimal().Should().Be(33.4m);
        items[4].GetProperty("share").GetDecimal().Should().Be(33.3m);
    }

    [Fact]
    public async Task ArchivedCategory_isStillIncluded()
    {
        var (db, userId, _, _) = await SeedAsync();
        await using var _db = db;
        var archived = await InsertCategoryAsync(db, userId, "Eski", color: "#112233", icon: "gift");
        await InsertTransactionAsync(db, userId, archived, "2026-05-09", 25m);
        await db.ExecuteAsync("UPDATE categories SET archived_at=now() WHERE id=@id", ("id", archived));
        await using var factory = Factory(db);

        var body = await SummaryAsync(factory, userId, "2026-05");

        body.GetProperty("byCategory").GetArrayLength().Should().Be(1);
        body.GetProperty("byCategory")[0].GetProperty("name").GetString().Should().Be("Eski");
        body.GetProperty("expense").GetDecimal().Should().Be(25m);
    }

    [Fact]
    public async Task PreviousMonth_reportsIncomeAndExpenseOfTheMonthBefore()
    {
        var (db, userId, expense, income) = await SeedAsync();
        await using var _db = db;
        await InsertTransactionAsync(db, userId, income, "2026-04-15", 2000m, "INCOME");
        await InsertTransactionAsync(db, userId, expense, "2026-04-16", 300m);
        await InsertTransactionAsync(db, userId, expense, "2026-04-30", 20m);
        await InsertTransactionAsync(db, userId, expense, "2026-05-02", 50m);
        await using var factory = Factory(db);

        var body = await SummaryAsync(factory, userId, "2026-05");

        body.GetProperty("expense").GetDecimal().Should().Be(50m);
        body.GetProperty("previousMonth").GetProperty("income").GetDecimal().Should().Be(2000m);
        body.GetProperty("previousMonth").GetProperty("expense").GetDecimal().Should().Be(320m);
    }

    [Fact]
    public async Task January_comparesWithDecemberOfThePreviousYear()
    {
        var (db, userId, expense, income) = await SeedAsync();
        await using var _db = db;
        await InsertTransactionAsync(db, userId, income, "2025-12-31", 700m, "INCOME");
        await InsertTransactionAsync(db, userId, expense, "2025-12-01", 90m);
        await InsertTransactionAsync(db, userId, expense, "2025-11-30", 5m);
        await InsertTransactionAsync(db, userId, expense, "2026-01-01", 30m);
        await using var factory = Factory(db);

        var body = await SummaryAsync(factory, userId, "2026-01");

        body.GetProperty("month").GetString().Should().Be("2026-01");
        body.GetProperty("expense").GetDecimal().Should().Be(30m);
        body.GetProperty("previousMonth").GetProperty("income").GetDecimal().Should().Be(700m);
        body.GetProperty("previousMonth").GetProperty("expense").GetDecimal().Should().Be(90m);
    }

    [Fact]
    public async Task BoundaryDays_firstAndLastDayAreIncluded_neighbouringDaysAreNot()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        await InsertTransactionAsync(db, userId, expense, "2028-01-31", 1m);
        await InsertTransactionAsync(db, userId, expense, "2028-02-01", 10m);
        await InsertTransactionAsync(db, userId, expense, "2028-02-29", 100m);
        await InsertTransactionAsync(db, userId, expense, "2028-03-01", 1000m);
        await using var factory = Factory(db);

        var body = await SummaryAsync(factory, userId, "2028-02");

        body.GetProperty("expense").GetDecimal().Should().Be(110m);
        body.GetProperty("transactionCount").GetInt32().Should().Be(2);
        body.GetProperty("previousMonth").GetProperty("expense").GetDecimal().Should().Be(1m);
    }

    [Fact]
    public async Task OtherUsersData_isNeverCounted()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        var otherId = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        var otherExpense = await InsertCategoryAsync(db, otherId, "Market");
        await InsertTransactionAsync(db, userId, expense, "2026-05-10", 10m);
        await InsertTransactionAsync(db, otherId, otherExpense, "2026-05-10", 999m);
        await InsertTransactionAsync(db, otherId, otherExpense, "2026-04-10", 888m);
        await using var factory = Factory(db);

        var body = await SummaryAsync(factory, userId, "2026-05");

        body.GetProperty("expense").GetDecimal().Should().Be(10m);
        body.GetProperty("transactionCount").GetInt32().Should().Be(1);
        body.GetProperty("byCategory").GetArrayLength().Should().Be(1);
        body.GetProperty("previousMonth").GetProperty("expense").GetDecimal().Should().Be(0m);
    }

    [Theory]
    [InlineData("", "Month is required")]
    [InlineData("?month=", "Month is required")]
    [InlineData("?month=2026-13", "Month must be in YYYY-MM format")]
    [InlineData("?month=2026-1", "Month must be in YYYY-MM format")]
    [InlineData("?month=26-12", "Month must be in YYYY-MM format")]
    [InlineData("?month=1899-12", "Month must be in YYYY-MM format")]
    [InlineData("?month=2026-05-01", "Month must be in YYYY-MM format")]
    public async Task BadOrMissingMonth_returns400(string query, string message)
    {
        var (db, userId, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, "/api/transactions/summary" + query, userId));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(response)).GetProperty("errors").GetProperty("month")[0].GetString().Should().Be(message);
    }

    [Fact]
    public async Task WithoutToken_returns401()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var factory = Factory(db);

        var response = await factory.CreateClient().GetAsync("/api/transactions/summary?month=2026-05");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
