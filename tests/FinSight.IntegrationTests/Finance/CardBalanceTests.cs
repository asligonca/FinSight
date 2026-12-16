using System.Globalization;
using System.Net;
using System.Text.Json;
using FinSight.IntegrationTests.Support;
using FinSight.IntegrationTests.Users;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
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

    [Fact]
    public async Task TomorrowExpense_doesNotChangeCurrentBalance()
    {
        var (db, userId, market, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, DebitBody);
        var tomorrow = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);
        await AddTransactionAsync(factory, userId, "EXPENSE", 250m, market, card,
            tomorrow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        var body = await GetCardAsync(factory, userId, card);
        Assert.Equal((1250.75m, 0m, 0), (body.GetProperty("currentBalance").GetDecimal(),
            body.GetProperty("changeSinceUpdate").GetDecimal(), body.GetProperty("transactionsSinceUpdate").GetInt32()));
    }

    [Fact]
    public async Task NextMonthExpense_doesNotIncreaseSpentThisMonth()
    {
        var (db, userId, market, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, DebitBody);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var next = new DateOnly(today.Year, today.Month, 1).AddMonths(1);
        await AddTransactionAsync(factory, userId, "EXPENSE", 50m, market, card);
        await AddTransactionAsync(factory, userId, "EXPENSE", 300m, market, card,
            next.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        var body = await GetCardAsync(factory, userId, card);
        Assert.Equal(50m, body.GetProperty("spentThisMonth").GetDecimal());
    }

    [Fact]
    public async Task ManualCorrection_toOriginalBalance_resetsActivity()
    {
        var (db, userId, market, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, DebitBody);
        await AddTransactionAsync(factory, userId, "EXPENSE", 250m, market, card);
        var before = await GetCardAsync(factory, userId, card);
        Assert.Equal(1000.75m, before.GetProperty("currentBalance").GetDecimal());
        var start = before.GetProperty("amountsUpdatedAt").GetDateTimeOffset();

        var patch = await SendAsync(factory, HttpMethod.Patch, "/api/cards/" + card, userId, """{"balance":1250.75}""");
        patch.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await GetCardAsync(factory, userId, card);
        Assert.Equal(250m, body.GetProperty("spentThisMonth").GetDecimal());
        Assert.Equal((true, 1250.75m, 0), (body.GetProperty("amountsUpdatedAt").GetDateTimeOffset() > start,
            body.GetProperty("currentBalance").GetDecimal(), body.GetProperty("transactionsSinceUpdate").GetInt32()));
    }

    [Fact]
    public async Task CreditSurplus_preservesAvailableAmount_withoutNegativeUsage()
    {
        var (db, userId, _, refund) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, CreditBody);
        await AddTransactionAsync(factory, userId, "INCOME", 20000m, refund, card);

        var body = await GetCardAsync(factory, userId, card);
        Assert.Equal(50000m, body.GetProperty("creditLimit").GetDecimal());
        Assert.Equal(52500m, body.GetProperty("currentAvailableLimit").GetDecimal());
        Assert.Equal((0m, 0m), (body.GetProperty("usedAmount").GetDecimal(), body.GetProperty("usagePercent").GetDecimal()));
    }

    [Theory]
    [InlineData(2028, 2, 29)]
    [InlineData(2026, 12, 31)]
    public async Task FutureExpense_becomesCurrentAtUtcMonthBoundary(int year, int month, int day)
    {
        var (db, userId, market, _) = await SeedAsync();
        await using var _db = db;
        var clock = new FakeTimeProvider(new DateTimeOffset(year, month, day, 23, 58, 0, TimeSpan.Zero));
        await using var original = Factory(db);
        await using var factory = original.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));
        var card = await CreateCardAsync(factory, userId, DebitBody);
        clock.Advance(TimeSpan.FromMinutes(1));
        var last = new DateOnly(year, month, day);
        await AddTransactionAsync(factory, userId, "EXPENSE", 50m, market, card, last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        await AddTransactionAsync(factory, userId, "EXPENSE", 100m, market, card, last.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        var before = await GetCardAsync(factory, userId, card);
        Assert.Equal(1200.75m, before.GetProperty("currentBalance").GetDecimal());
        Assert.Equal(50m, before.GetProperty("spentThisMonth").GetDecimal());
        clock.Advance(TimeSpan.FromMinutes(1));
        var after = await GetCardAsync(factory, userId, card);
        Assert.Equal(1100.75m, after.GetProperty("currentBalance").GetDecimal());
        Assert.Equal(100m, after.GetProperty("spentThisMonth").GetDecimal());
    }

    [Fact]
    public async Task OverLimit_keepsActualUsageAndMetadataEditsDoNotResetIt()
    {
        var (db, userId, market, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, CreditBody);
        await AddTransactionAsync(factory, userId, "EXPENSE", 35000m, market, card);
        var before = await GetCardAsync(factory, userId, card);
        var patch = await SendAsync(factory, HttpMethod.Patch, "/api/cards/" + card, userId, """{"name":"Gold","color":"#00796B"}""");
        patch.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await GetCardAsync(factory, userId, card);
        Assert.Equal("Gold", body.GetProperty("name").GetString());
        Assert.Equal("#00796B", body.GetProperty("color").GetString());
        Assert.Equal(before.GetProperty("amountsUpdatedAt").GetDateTimeOffset(), body.GetProperty("amountsUpdatedAt").GetDateTimeOffset());
        Assert.Equal(-2500m, body.GetProperty("currentAvailableLimit").GetDecimal());
        Assert.Equal(52500m, body.GetProperty("usedAmount").GetDecimal());
        Assert.Equal(105m, body.GetProperty("usagePercent").GetDecimal());
    }

    [Fact]
    public async Task CreditCorrection_toOriginalAvailableLimit_resetsOnlyOnce()
    {
        var (db, userId, market, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, CreditBody);
        await AddTransactionAsync(factory, userId, "EXPENSE", 100m, market, card);
        const string correction = """{"availableLimit":32500}""";
        var url = "/api/cards/" + card;
        var first = await SendAsync(factory, HttpMethod.Patch, url, userId, correction);
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await JsonOf(first);
        Assert.Equal(32500m, body.GetProperty("currentAvailableLimit").GetDecimal());
        Assert.Equal(100m, body.GetProperty("spentThisMonth").GetDecimal());
        var again = await SendAsync(factory, HttpMethod.Patch, url, userId, correction);
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        Assert.Equal(body.GetProperty("amountsUpdatedAt").GetDateTimeOffset(),
            (await JsonOf(again)).GetProperty("amountsUpdatedAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task DeleteAndImportUndo_restoreBalanceAndMonthSpend()
    {
        var (db, userId, market, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, DebitBody);
        var transaction = await AddTransactionAsync(factory, userId, "EXPENSE", 50m, market, card);
        var payload = JsonSerializer.Serialize(new { fileName = "test.csv", cardId = card,
            rows = new[] { new { line = 2, type = "EXPENSE", amount = 100, occurredOn = Today(), categoryId = market } } });
        var import = await SendAsync(factory, HttpMethod.Post, "/api/transactions/imports", userId, payload);
        import.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await JsonOf(import)).GetProperty("importId").GetInt64();
        Assert.Equal(1100.75m, (await GetCardAsync(factory, userId, card)).GetProperty("currentBalance").GetDecimal());
        (await SendAsync(factory, HttpMethod.Delete, "/api/transactions/" + transaction, userId)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        Assert.Equal(1150.75m, (await GetCardAsync(factory, userId, card)).GetProperty("currentBalance").GetDecimal());
        (await SendAsync(factory, HttpMethod.Delete, "/api/transactions/imports/" + id, userId)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var after = await GetCardAsync(factory, userId, card);
        Assert.Equal(1250.75m, after.GetProperty("currentBalance").GetDecimal());
        Assert.Equal(0m, after.GetProperty("spentThisMonth").GetDecimal());
    }

    [Theory]
    [InlineData("insert", 1200, 300)]
    [InlineData("edit", 1250, 100)]
    [InlineData("delete", 1250, 0)]
    public async Task Correction_overlappingTransactionWrite_usesCreationTimeCutoff(string operation, int balance, int spent)
    {
        var (db, userId, market, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, DebitBody);
        var id = await AddTransactionAsync(factory, userId, "EXPENSE", 250m, market, card);

        // Hold the correction at UPDATE while allowing foreign key checks on the same card.
        await using var blocker = await db.OpenAsync();
        await using var tx = await blocker.BeginTransactionAsync();
        await using var locked = new NpgsqlCommand("SELECT id FROM cards WHERE id=@id FOR NO KEY UPDATE", blocker, tx);
        locked.Parameters.AddWithValue("id", card);
        await locked.ExecuteScalarAsync();
        var pending = SendAsync(factory, HttpMethod.Patch, "/api/cards/" + card, userId, """{"balance":1250.75}""");
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await using var blocked = new NpgsqlCommand(
                "SELECT EXISTS(SELECT FROM pg_locks WHERE NOT granted AND pg_backend_pid() = ANY(pg_blocking_pids(pid)))", blocker, tx);
            while (await blocked.ExecuteScalarAsync(timeout.Token) is not true)
            {
                await Task.Delay(10, timeout.Token);
            }

            if (operation == "insert")
            {
                await AddTransactionAsync(factory, userId, "EXPENSE", 50m, market, card).WaitAsync(timeout.Token);
            }
            else
            {
                var edit = operation == "edit";
                var response = await SendAsync(factory, edit ? HttpMethod.Patch : HttpMethod.Delete,
                    "/api/transactions/" + id, userId, edit ? """{"amount":100}""" : null).WaitAsync(timeout.Token);
                response.StatusCode.Should().Be(edit ? HttpStatusCode.OK : HttpStatusCode.NoContent);
            }
        }
        finally
        {
            await tx.CommitAsync();
        }
        (await pending).StatusCode.Should().Be(HttpStatusCode.OK);
        var after = await GetCardAsync(factory, userId, card);
        Assert.Equal(balance + 0.75m, after.GetProperty("currentBalance").GetDecimal());
        Assert.Equal((decimal)spent, after.GetProperty("spentThisMonth").GetDecimal());
    }
}
