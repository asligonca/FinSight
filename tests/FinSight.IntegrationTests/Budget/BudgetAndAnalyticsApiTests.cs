using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FinSight.IntegrationTests.Support;
using FinSight.IntegrationTests.Users;
using FinSight.Modules.Auth.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.IntegrationTests.Budget;

[Collection(DatabaseCollection.Name)]
public class BudgetAndAnalyticsApiTests(PostgresTemplateFixture fixture)
{
    private static WebApplicationFactory<Program> Factory(TestDatabase db) => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseSetting("JWT_SECRET", "dGVzdC1qd3Qtc2VjcmV0LXRlc3Qtand0LXNlY3JldC0xMjM0NTY3OA==");
        b.UseSetting("DB_URL", db.DatabaseUrl);
        b.UseSetting("DB_USERNAME", db.Username);
        b.UseSetting("DB_PASSWORD", db.Password);
        b.UseSetting("FINSIGHT_SCHEMA_VALIDATE", "true");
    });

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(
        WebApplicationFactory<Program> factory, HttpMethod method, string url, long userId, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        var token = factory.Services.GetRequiredService<IJwtService>().GenerateAccessToken(userId, true);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }
        var response = await factory.CreateClient().SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    private static Task<long> InsertCategoryAsync(TestDatabase db, long userId, string name, string type = "EXPENSE")
        => db.ScalarAsync<long>(
            "INSERT INTO categories (user_id, name, type, color, icon) VALUES (@u, @n, @t, '#F57C00', 'cart') RETURNING id",
            ("u", userId), ("n", name), ("t", type));

    private static Task InsertTransactionAsync(TestDatabase db, long userId, long categoryId, string date, decimal amount, string type = "EXPENSE")
        => db.ExecuteAsync(
            "INSERT INTO transactions (user_id, category_id, type, amount, occurred_on) VALUES (@u, @c, @t, @a, @d::date)",
            ("u", userId), ("c", categoryId), ("t", type), ("a", amount), ("d", date));

    [Fact]
    public async Task Budget_lifecycle_createReadUpdateCopyDelete()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var market = await InsertCategoryAsync(db, userId, "Market");
        await InsertTransactionAsync(db, userId, market, "2026-05-10", 90m);
        await InsertTransactionAsync(db, userId, market, "2026-06-01", 500m);
        await using var factory = Factory(db);

        var created = await SendAsync(factory, HttpMethod.Post, "/api/budgets", userId, new { month = "2026-05", categoryId = market, amount = 100m });
        created.Status.Should().Be(HttpStatusCode.Created);
        created.Body.GetProperty("spent").GetDecimal().Should().Be(90m);
        created.Body.GetProperty("status").GetString().Should().Be("WARNING");
        var id = created.Body.GetProperty("id").GetInt64();

        var duplicate = await SendAsync(factory, HttpMethod.Post, "/api/budgets", userId, new { month = "2026-05", categoryId = market, amount = 100m });
        duplicate.Status.Should().Be(HttpStatusCode.Conflict);
        duplicate.Body.GetProperty("code").GetString().Should().Be("BUDGET_ALREADY_EXISTS");

        var updated = await SendAsync(factory, HttpMethod.Patch, $"/api/budgets/{id}", userId, new { amount = "80.00" });
        updated.Body.GetProperty("status").GetString().Should().Be("EXCEEDED");

        var copied = await SendAsync(factory, HttpMethod.Post, "/api/budgets/copy", userId, new { from = "2026-05", to = "2026-06" });
        copied.Body.GetProperty("copied").GetInt32().Should().Be(1);

        var june = await SendAsync(factory, HttpMethod.Get, "/api/budgets?month=2026-06", userId);
        june.Body.GetProperty("totalBudget").GetDecimal().Should().Be(80m);
        june.Body.GetProperty("totalSpent").GetDecimal().Should().Be(500m);

        (await SendAsync(factory, HttpMethod.Delete, $"/api/budgets/{id}", userId)).Status.Should().Be(HttpStatusCode.NoContent);
        (await SendAsync(factory, HttpMethod.Get, $"/api/budgets/{id}", userId)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Budget_ofAnotherUser_isNotFound()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var owner = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var other = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        var market = await InsertCategoryAsync(db, owner, "Market");
        var id = await db.ScalarAsync<long>(
            "INSERT INTO budgets (user_id, category_id, month, amount) VALUES (@u, @c, DATE '2026-05-01', 100) RETURNING id", ("u", owner), ("c", market));
        await using var factory = Factory(db);

        (await SendAsync(factory, HttpMethod.Get, $"/api/budgets/{id}", other)).Status.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(factory, HttpMethod.Patch, $"/api/budgets/{id}", other, new { amount = 5 })).Status.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(factory, HttpMethod.Delete, $"/api/budgets/{id}", other)).Status.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(factory, HttpMethod.Post, "/api/budgets", other, new { month = "2026-05", categoryId = market, amount = 5 })).Status.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Budget_forIncomeCategory_isRejected()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var salary = await InsertCategoryAsync(db, userId, "Maaş", "INCOME");
        await using var factory = Factory(db);

        var result = await SendAsync(factory, HttpMethod.Post, "/api/budgets", userId, new { month = "2026-05", categoryId = salary, amount = 5 });

        result.Status.Should().Be(HttpStatusCode.BadRequest);
        result.Body.GetProperty("code").GetString().Should().Be("BUDGET_CATEGORY_NOT_EXPENSE");
    }

    [Fact]
    public async Task DeletingACategoryWithoutTransactions_alsoDeletesItsBudgets()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var market = await InsertCategoryAsync(db, userId, "Market");
        await using var factory = Factory(db);
        await SendAsync(factory, HttpMethod.Post, "/api/budgets", userId, new { month = "2026-05", categoryId = market, amount = 5 });

        (await SendAsync(factory, HttpMethod.Delete, $"/api/categories/{market}", userId)).Status.Should().Be(HttpStatusCode.NoContent);

        (await db.ScalarAsync<long>("SELECT count(*) FROM budgets")).Should().Be(0);
    }

    [Fact]
    public async Task ForecastAndOverview_readTheUsersOwnHistory()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var other = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        var market = await InsertCategoryAsync(db, userId, "Market");
        var salary = await InsertCategoryAsync(db, userId, "Maaş", "INCOME");
        var foreign = await InsertCategoryAsync(db, other, "Market");
        await InsertTransactionAsync(db, userId, market, "2026-03-31", 100m);
        await InsertTransactionAsync(db, userId, market, "2026-04-01", 200m);
        await InsertTransactionAsync(db, userId, salary, "2026-04-01", 1000m, "INCOME");
        await InsertTransactionAsync(db, other, foreign, "2026-04-01", 7777m);
        await using var factory = Factory(db);

        var forecast = await SendAsync(factory, HttpMethod.Get, "/api/budgets/forecast?month=2026-05", userId);
        forecast.Body.GetProperty("total").GetDecimal().Should().Be(166.67m);
        forecast.Body.GetProperty("basedOnMonths").GetArrayLength().Should().Be(2);

        var overview = await SendAsync(factory, HttpMethod.Get, "/api/analytics/overview?to=2026-04&months=3", userId);
        overview.Body.GetProperty("months").GetArrayLength().Should().Be(3);
        overview.Body.GetProperty("totals").GetProperty("expense").GetDecimal().Should().Be(300m);
        overview.Body.GetProperty("totals").GetProperty("savingsRate").GetDecimal().Should().Be(70.0m);
        overview.Body.GetProperty("expenseCategories")[0].GetProperty("monthlyTotals").EnumerateArray().Select(v => v.GetDecimal()).Should().Equal(0m, 100m, 200m);

        var health = await SendAsync(factory, HttpMethod.Get, "/api/analytics/health?month=2026-04", userId);
        health.Body.GetProperty("score").GetInt32().Should().Be(48);
        health.Body.GetProperty("level").GetString().Should().Be("FAIR");
        health.Body.GetProperty("factors").EnumerateArray().Select(f => f.GetProperty("type").GetString())
            .Should().Equal("SAVINGS_RATE", "SPENDING_STABILITY", "SPENDING_TREND", "CATEGORY_BALANCE");
    }

    [Theory]
    [InlineData("/api/analytics/health")]
    [InlineData("/api/analytics/health?month=2026-13")]
    public async Task Health_withoutAValidMonth_isRejected(string url)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        await using var factory = Factory(db);

        (await SendAsync(factory, HttpMethod.Get, url, userId)).Status.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("/api/budgets?month=2026-05")]
    [InlineData("/api/budgets/forecast?month=2026-05")]
    [InlineData("/api/analytics/overview?to=2026-05")]
    [InlineData("/api/analytics/health?month=2026-05")]
    public async Task Endpoints_requireAuthentication(string url)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var factory = Factory(db);

        (await factory.CreateClient().GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
