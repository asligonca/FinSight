using System.Globalization;
using System.Net;
using System.Text.Json;
using FinSight.IntegrationTests.Support;
using FinSight.IntegrationTests.Users;
using Microsoft.AspNetCore.Mvc.Testing;
using static FinSight.IntegrationTests.Finance.CardApiTests;

namespace FinSight.IntegrationTests.Finance;

[Collection(DatabaseCollection.Name)]
public class CardBalanceTests(PostgresTemplateFixture fixture)
{
    private static string Today() => DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task<(TestDatabase Db, long UserId, long Market, long Refund)> SeedAsync()
    {
        var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var market = await InsertCategoryAsync(db, userId);
        var refund = await InsertCategoryAsync(db, userId, "İade", "INCOME");
        return (db, userId, market, refund);
    }

    private static async Task<long> AddTransactionAsync(WebApplicationFactory<Program> factory, long userId, string type, decimal amount, long categoryId, long? cardId, string? occurredOn = null)
    {
        var json = "{\"type\":\"" + type + "\",\"amount\":" + amount.ToString(CultureInfo.InvariantCulture)
            + ",\"occurredOn\":\"" + (occurredOn ?? Today()) + "\",\"categoryId\":" + categoryId
            + (cardId is null ? "" : ",\"cardId\":" + cardId) + "}";
        var response = await SendAsync(factory, HttpMethod.Post, "/api/transactions", userId, json);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await JsonOf(response)).GetProperty("id").GetInt64();
    }

    private static async Task<JsonElement> GetCardAsync(WebApplicationFactory<Program> factory, long userId, long cardId)
    {
        var response = await SendAsync(factory, HttpMethod.Get, "/api/cards/" + cardId, userId);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await JsonOf(response);
    }

    [Fact]
    public async Task DebitCard_expenseAfterManualBalance_lowersCurrentBalance()
    {
        var (db, userId, market, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, DebitBody);

        await AddTransactionAsync(factory, userId, "EXPENSE", 250m, market, card);

        var body = await GetCardAsync(factory, userId, card);
        body.GetProperty("balance").GetDecimal().Should().Be(1250.75m);
        body.GetProperty("currentBalance").GetDecimal().Should().Be(1000.75m);
        body.GetProperty("changeSinceUpdate").GetDecimal().Should().Be(-250m);
        body.GetProperty("transactionsSinceUpdate").GetInt32().Should().Be(1);
        body.GetProperty("spentThisMonth").GetDecimal().Should().Be(250m);
        body.GetProperty("currentAvailableLimit").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task CreditCard_expenseAndRefund_moveAvailableLimitAndUsage()
    {
        var (db, userId, market, refund) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, CreditBody);

        await AddTransactionAsync(factory, userId, "EXPENSE", 2500m, market, card);
        await AddTransactionAsync(factory, userId, "INCOME", 500m, refund, card);

        var body = await GetCardAsync(factory, userId, card);
        body.GetProperty("availableLimit").GetDecimal().Should().Be(32500m);
        body.GetProperty("currentAvailableLimit").GetDecimal().Should().Be(30500m);
        body.GetProperty("usedAmount").GetDecimal().Should().Be(19500m);
        body.GetProperty("usagePercent").GetDecimal().Should().Be(39.0m);
        body.GetProperty("changeSinceUpdate").GetDecimal().Should().Be(-2000m);
        body.GetProperty("transactionsSinceUpdate").GetInt32().Should().Be(2);
        body.GetProperty("spentThisMonth").GetDecimal().Should().Be(2500m);
        body.GetProperty("currentBalance").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task OlderDatedTransaction_isNotCountedTwice()
    {
        var (db, userId, market, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, DebitBody);
        var yesterday = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        await AddTransactionAsync(factory, userId, "EXPENSE", 99m, market, card, yesterday);

        var body = await GetCardAsync(factory, userId, card);
        body.GetProperty("currentBalance").GetDecimal().Should().Be(1250.75m);
        body.GetProperty("transactionsSinceUpdate").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task ManualUpdate_resetsStartingPoint()
    {
        var (db, userId, market, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, DebitBody);
        await AddTransactionAsync(factory, userId, "EXPENSE", 250m, market, card);

        var patch = await SendAsync(factory, HttpMethod.Patch, "/api/cards/" + card, userId, """{"balance":800}""");
        patch.StatusCode.Should().Be(HttpStatusCode.OK);
        var patched = await JsonOf(patch);
        patched.GetProperty("currentBalance").GetDecimal().Should().Be(800m);
        patched.GetProperty("transactionsSinceUpdate").GetInt32().Should().Be(0);
        patched.GetProperty("spentThisMonth").GetDecimal().Should().Be(250m);

        await AddTransactionAsync(factory, userId, "EXPENSE", 50m, market, card);
        (await GetCardAsync(factory, userId, card)).GetProperty("currentBalance").GetDecimal().Should().Be(750m);
    }

    [Fact]
    public async Task RemovingCardOrEditingAmount_updatesCurrentBalance()
    {
        var (db, userId, market, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, DebitBody);
        var tx = await AddTransactionAsync(factory, userId, "EXPENSE", 250m, market, card);

        (await SendAsync(factory, HttpMethod.Patch, "/api/transactions/" + tx, userId, """{"amount":100}""")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetCardAsync(factory, userId, card)).GetProperty("currentBalance").GetDecimal().Should().Be(1150.75m);

        (await SendAsync(factory, HttpMethod.Patch, "/api/transactions/" + tx, userId, """{"cardId":null}""")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetCardAsync(factory, userId, card)).GetProperty("currentBalance").GetDecimal().Should().Be(1250.75m);
    }

    [Fact]
    public async Task List_includesCurrentValues_andTransactionsWithoutCardDoNotCount()
    {
        var (db, userId, market, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, DebitBody);
        await AddTransactionAsync(factory, userId, "EXPENSE", 10m, market, card);
        await AddTransactionAsync(factory, userId, "EXPENSE", 999m, market, null);

        var response = await SendAsync(factory, HttpMethod.Get, "/api/cards", userId);
        var item = (await JsonOf(response)).EnumerateArray().Single();
        item.GetProperty("currentBalance").GetDecimal().Should().Be(1240.75m);
        item.GetProperty("spentThisMonth").GetDecimal().Should().Be(10m);
    }

    [Fact]
    public async Task ImportWithCard_countsTodayRowsOnly()
    {
        var (db, userId, market, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, DebitBody);
        var body = "{\"fileName\":\"ekstre.csv\",\"cardId\":" + card + ",\"rows\":["
            + "{\"line\":2,\"type\":\"EXPENSE\",\"amount\":45,\"occurredOn\":\"2026-01-05\",\"categoryId\":" + market + ",\"description\":\"Eski\"},"
            + "{\"line\":3,\"type\":\"EXPENSE\",\"amount\":30,\"occurredOn\":\"" + Today() + "\",\"categoryId\":" + market + ",\"description\":\"Bugün\"}]}";

        var import = await SendAsync(factory, HttpMethod.Post, "/api/transactions/imports", userId, body);
        import.StatusCode.Should().Be(HttpStatusCode.Created, await import.Content.ReadAsStringAsync());

        var result = await GetCardAsync(factory, userId, card);
        result.GetProperty("currentBalance").GetDecimal().Should().Be(1220.75m);
        result.GetProperty("transactionsSinceUpdate").GetInt32().Should().Be(1);
    }
}
