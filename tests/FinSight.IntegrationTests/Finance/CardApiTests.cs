using System.Net;
using System.Text;
using System.Text.Json;
using FinSight.IntegrationTests.Support;
using FinSight.IntegrationTests.Users;
using FinSight.Modules.Auth.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.IntegrationTests.Finance;

[Collection(DatabaseCollection.Name)]
public class CardApiTests(PostgresTemplateFixture fixture)
{
    internal const string CreditBody = """{"type":"CREDIT","name":"Axess","bankName":"Akbank","lastFour":"1234","color":"#c8102e","creditLimit":50000,"availableLimit":32500}""";
    internal const string DebitBody = """{"type":"DEBIT","name":"Vadesiz","bankName":"Ziraat","color":"#00AA00","balance":"1250.75"}""";

    internal static WebApplicationFactory<Program> Factory(TestDatabase db) => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseSetting("JWT_SECRET", "dGVzdC1qd3Qtc2VjcmV0LXRlc3Qtand0LXNlY3JldC0xMjM0NTY3OA==");
        b.UseSetting("DB_URL", db.DatabaseUrl);
        b.UseSetting("DB_USERNAME", db.Username);
        b.UseSetting("DB_PASSWORD", db.Password);
        b.UseSetting("FINSIGHT_SCHEMA_VALIDATE", "true");
    });

    internal static HttpRequestMessage Request(WebApplicationFactory<Program> factory, HttpMethod method, string url, long userId, string? json = null, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, url);
        var token = factory.Services.GetRequiredService<IJwtService>().GenerateAccessToken(userId, true);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }
        else if (content is not null)
        {
            request.Content = content;
        }
        return request;
    }

    internal static Task<HttpResponseMessage> SendAsync(WebApplicationFactory<Program> factory, HttpMethod method, string url, long userId, string? json = null, HttpContent? content = null)
        => factory.CreateClient().SendAsync(Request(factory, method, url, userId, json, content));

    internal static async Task<JsonElement> JsonOf(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    internal static Task<long> InsertCategoryAsync(TestDatabase db, long userId, string name = "Market", string type = "EXPENSE")
        => db.ScalarAsync<long>(
            "INSERT INTO categories (user_id, name, type, color, icon) VALUES (@u, @n, @t, '#F57C00', 'cart') RETURNING id",
            ("u", userId), ("n", name), ("t", type));

    internal static Task<long> InsertCardAsync(TestDatabase db, long userId, string name = "Axess")
        => db.ScalarAsync<long>(
            "INSERT INTO cards (user_id, type, name, bank_name, color, credit_limit, available_limit) VALUES (@u, 'CREDIT', @n, 'Akbank', '#C8102E', 1000, 400) RETURNING id",
            ("u", userId), ("n", name));

    internal static async Task<long> CreateCardAsync(WebApplicationFactory<Program> factory, long userId, string body)
    {
        var response = await SendAsync(factory, HttpMethod.Post, "/api/cards", userId, body);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await JsonOf(response)).GetProperty("id").GetInt64();
    }

    internal static MultipartFormDataContent PreviewContent(string csv, long? cardId)
    {
        var content = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "ekstre.csv" } };
        if (cardId is not null)
        {
            content.Add(new StringContent(cardId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)), "cardId");
        }
        return content;
    }

    internal static string ImportBody(long categoryId, long? cardId, string description = "Migros")
        => "{\"fileName\":\"ekstre.csv\"" + (cardId is null ? "" : ",\"cardId\":" + cardId)
           + ",\"rows\":[{\"line\":2,\"type\":\"EXPENSE\",\"amount\":45,\"occurredOn\":\"2026-12-01\",\"categoryId\":" + categoryId + ",\"description\":\"" + description + "\"}]}";

    private async Task<(TestDatabase Db, long UserId, long Market)> SeedAsync()
    {
        var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var market = await InsertCategoryAsync(db, userId);
        return (db, userId, market);
    }

    [Fact]
    public async Task Create_creditCard_returns201WithUsage()
    {
        var (db, userId, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await SendAsync(factory, HttpMethod.Post, "/api/cards", userId, CreditBody);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await JsonOf(response);
        var id = body.GetProperty("id").GetInt64();
        response.Headers.Location!.ToString().Should().EndWith("/api/cards/" + id);
        body.GetProperty("type").GetString().Should().Be("CREDIT");
        body.GetProperty("name").GetString().Should().Be("Axess");
        body.GetProperty("bankName").GetString().Should().Be("Akbank");
        body.GetProperty("lastFour").GetString().Should().Be("1234");
        body.GetProperty("color").GetString().Should().Be("#C8102E");
        body.GetProperty("balance").ValueKind.Should().Be(JsonValueKind.Null);
        body.GetProperty("creditLimit").GetDecimal().Should().Be(50000m);
        body.GetProperty("availableLimit").GetDecimal().Should().Be(32500m);
        body.GetProperty("usedAmount").GetDecimal().Should().Be(17500m);
        body.GetProperty("usagePercent").GetDecimal().Should().Be(35.0m);
        body.TryGetProperty("amountsUpdatedAt", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Create_debitCard_hasBalanceAndNoUsage()
    {
        var (db, userId, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await SendAsync(factory, HttpMethod.Post, "/api/cards", userId, DebitBody);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await JsonOf(response);
        body.GetProperty("balance").GetDecimal().Should().Be(1250.75m);
        body.GetProperty("lastFour").ValueKind.Should().Be(JsonValueKind.Null);
        body.GetProperty("creditLimit").ValueKind.Should().Be(JsonValueKind.Null);
        body.GetProperty("usagePercent").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Create_invalid_returnsFieldErrors()
    {
        var (db, userId, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await SendAsync(factory, HttpMethod.Post, "/api/cards", userId,
            """{"type":"CREDIT","name":" ","bankName":"Akbank","lastFour":"12345","color":"red","creditLimit":100,"availableLimit":150.5}""");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await JsonOf(response)).GetProperty("errors");
        errors.GetProperty("name")[0].GetString().Should().Be("Name is required");
        errors.GetProperty("lastFour")[0].GetString().Should().Be("Last four must be exactly 4 digits");
        errors.GetProperty("color")[0].GetString().Should().Be("Color must be in #RRGGBB format");
    }

    [Theory]
    [InlineData("""{"type":"CREDIT","name":"A","bankName":"B","color":"#000000","creditLimit":100,"availableLimit":150.5}""", "availableLimit", "Available limit cannot be greater than the credit limit")]
    [InlineData("""{"type":"CREDIT","name":"A","bankName":"B","color":"#000000","creditLimit":0,"availableLimit":0}""", "creditLimit", "Credit limit must be greater than 0")]
    [InlineData("""{"type":"CREDIT","name":"A","bankName":"B","color":"#000000","availableLimit":0}""", "creditLimit", "Credit limit is required for a credit card")]
    [InlineData("""{"type":"DEBIT","name":"A","bankName":"B","color":"#000000","balance":-5}""", "balance", "Balance must be 0 or greater")]
    [InlineData("""{"type":"DEBIT","name":"A","bankName":"B","color":"#000000","balance":5,"creditLimit":10}""", "creditLimit", "Credit limit must be empty for a debit card")]
    [InlineData("""{"type":"DEBIT","name":"A","bankName":"B","color":"#000000","balance":1.234}""", "balance", "Can have at most 2 decimal places")]
    [InlineData("""{"type":"DEBIT","name":"A","bankName":"B","color":"#000000","balance":"NaN"}""", "balance", "Must be a number")]
    public async Task Create_amountRules_returnFieldError(string json, string field, string message)
    {
        var (db, userId, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await SendAsync(factory, HttpMethod.Post, "/api/cards", userId, json);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(response)).GetProperty("errors").GetProperty(field)[0].GetString().Should().Be(message);
    }

    [Fact]
    public async Task Create_duplicateName_returns409()
    {
        var (db, userId, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        await CreateCardAsync(factory, userId, CreditBody);

        var response = await SendAsync(factory, HttpMethod.Post, "/api/cards", userId, CreditBody.Replace("\"Axess\"", "\"  AXESS \""));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await JsonOf(response)).GetProperty("code").GetString().Should().Be("CARD_NAME_TAKEN");
    }

    [Fact]
    public async Task List_returnsOwnCardsSortedByName()
    {
        var (db, userId, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        await CreateCardAsync(factory, userId, DebitBody);
        await CreateCardAsync(factory, userId, CreditBody);

        var response = await SendAsync(factory, HttpMethod.Get, "/api/cards", userId);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await JsonOf(response)).EnumerateArray().Select(c => c.GetProperty("name").GetString()).Should().Equal("Axess", "Vadesiz");
    }

    [Fact]
    public async Task Update_limits_recalculatesUsageAndTimestamp()
    {
        var (db, userId, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var id = await CreateCardAsync(factory, userId, CreditBody);
        var before = (await JsonOf(await SendAsync(factory, HttpMethod.Get, "/api/cards/" + id, userId))).GetProperty("amountsUpdatedAt").GetDateTimeOffset();

        var response = await SendAsync(factory, HttpMethod.Patch, "/api/cards/" + id, userId, """{"availableLimit":10000,"lastFour":null,"name":"Axess Gold"}""");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await JsonOf(response);
        body.GetProperty("name").GetString().Should().Be("Axess Gold");
        body.GetProperty("lastFour").ValueKind.Should().Be(JsonValueKind.Null);
        body.GetProperty("usedAmount").GetDecimal().Should().Be(40000m);
        body.GetProperty("usagePercent").GetDecimal().Should().Be(80.0m);
        body.GetProperty("amountsUpdatedAt").GetDateTimeOffset().Should().BeOnOrAfter(before);
    }

    [Fact]
    public async Task Update_typeChange_clearsOldAmounts()
    {
        var (db, userId, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var id = await CreateCardAsync(factory, userId, CreditBody);

        var missing = await SendAsync(factory, HttpMethod.Patch, "/api/cards/" + id, userId, """{"type":"DEBIT"}""");
        var response = await SendAsync(factory, HttpMethod.Patch, "/api/cards/" + id, userId, """{"type":"DEBIT","balance":300}""");

        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(missing)).GetProperty("errors").GetProperty("balance")[0].GetString().Should().Be("Balance is required for a debit card");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await JsonOf(response);
        body.GetProperty("type").GetString().Should().Be("DEBIT");
        body.GetProperty("balance").GetDecimal().Should().Be(300m);
        body.GetProperty("creditLimit").ValueKind.Should().Be(JsonValueKind.Null);
        body.GetProperty("availableLimit").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Update_emptyBody_returns400()
    {
        var (db, userId, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var id = await CreateCardAsync(factory, userId, CreditBody);

        var response = await SendAsync(factory, HttpMethod.Patch, "/api/cards/" + id, userId, "{}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Transaction_canBeCreatedWithCard_filteredAndCardRemoved()
    {
        var (db, userId, market) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, CreditBody);
        await SendAsync(factory, HttpMethod.Post, "/api/transactions", userId,
            "{\"type\":\"EXPENSE\",\"amount\":10,\"occurredOn\":\"2026-05-17\",\"categoryId\":" + market + "}");

        var created = await SendAsync(factory, HttpMethod.Post, "/api/transactions", userId,
            "{\"type\":\"EXPENSE\",\"amount\":20,\"occurredOn\":\"2026-05-18\",\"categoryId\":" + market + ",\"cardId\":" + card + "}");

        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await JsonOf(created);
        var id = body.GetProperty("id").GetInt64();
        body.GetProperty("cardId").GetInt64().Should().Be(card);
        body.GetProperty("cardName").GetString().Should().Be("Axess");
        body.GetProperty("cardColor").GetString().Should().Be("#C8102E");

        var filtered = await JsonOf(await SendAsync(factory, HttpMethod.Get, "/api/transactions?cardId=" + card, userId));
        filtered.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetInt64()).Should().Equal(id);
        filtered.GetProperty("items")[0].GetProperty("cardName").GetString().Should().Be("Axess");
        var all = await JsonOf(await SendAsync(factory, HttpMethod.Get, "/api/transactions", userId));
        all.GetProperty("totalCount").GetInt32().Should().Be(2);

        var removed = await SendAsync(factory, HttpMethod.Patch, "/api/transactions/" + id, userId, """{"cardId":null}""");
        removed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await JsonOf(removed)).GetProperty("cardId").ValueKind.Should().Be(JsonValueKind.Null);
        var single = await JsonOf(await SendAsync(factory, HttpMethod.Get, "/api/transactions/" + id, userId));
        single.GetProperty("cardId").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Transaction_patchWithoutCardId_keepsCard()
    {
        var (db, userId, market) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, CreditBody);
        var created = await JsonOf(await SendAsync(factory, HttpMethod.Post, "/api/transactions", userId,
            "{\"type\":\"EXPENSE\",\"amount\":20,\"occurredOn\":\"2026-05-18\",\"categoryId\":" + market + ",\"cardId\":" + card + "}"));

        var response = await SendAsync(factory, HttpMethod.Patch, "/api/transactions/" + created.GetProperty("id").GetInt64(), userId, """{"amount":25}""");

        (await JsonOf(response)).GetProperty("cardId").GetInt64().Should().Be(card);
    }

    [Fact]
    public async Task Transaction_invalidCardIdFormat_returns400()
    {
        var (db, userId, market) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var body = await SendAsync(factory, HttpMethod.Post, "/api/transactions", userId,
            "{\"type\":\"EXPENSE\",\"amount\":20,\"occurredOn\":\"2026-05-18\",\"categoryId\":" + market + ",\"cardId\":-1}");
        var query = await SendAsync(factory, HttpMethod.Get, "/api/transactions?cardId=abc", userId);

        body.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(body)).GetProperty("errors").GetProperty("cardId")[0].GetString().Should().Be("Must be a positive integer");
        query.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Import_withCard_storesCardOnEveryRow()
    {
        var (db, userId, market) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var card = await CreateCardAsync(factory, userId, CreditBody);

        var response = await SendAsync(factory, HttpMethod.Post, "/api/transactions/imports", userId, ImportBody(market, card));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions WHERE card_id = @c AND source = 'IMPORT'", ("c", card))).Should().Be(1);
    }

    [Fact]
    public async Task Import_sameRowOnTwoCards_isImportedTwice_andRepeatPerCardIsSkipped()
    {
        var (db, userId, market) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var axess = await CreateCardAsync(factory, userId, CreditBody);
        var debit = await CreateCardAsync(factory, userId, DebitBody);

        var first = await JsonOf(await SendAsync(factory, HttpMethod.Post, "/api/transactions/imports", userId, ImportBody(market, axess)));
        var second = await JsonOf(await SendAsync(factory, HttpMethod.Post, "/api/transactions/imports", userId, ImportBody(market, debit)));
        var repeat = await JsonOf(await SendAsync(factory, HttpMethod.Post, "/api/transactions/imports", userId, ImportBody(market, debit)));

        first.GetProperty("imported").GetInt32().Should().Be(1);
        second.GetProperty("imported").GetInt32().Should().Be(1);
        repeat.GetProperty("imported").GetInt32().Should().Be(0);
        repeat.GetProperty("skippedAlreadyImported").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task Import_withoutCard_keepsOldFingerprintBehaviour()
    {
        var (db, userId, market) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var first = await JsonOf(await SendAsync(factory, HttpMethod.Post, "/api/transactions/imports", userId, ImportBody(market, null)));
        var repeat = await JsonOf(await SendAsync(factory, HttpMethod.Post, "/api/transactions/imports", userId, ImportBody(market, null)));

        first.GetProperty("imported").GetInt32().Should().Be(1);
        repeat.GetProperty("skippedAlreadyImported").GetInt32().Should().Be(1);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions WHERE card_id IS NULL")).Should().Be(1);
    }

    [Fact]
    public async Task Preview_marksAlreadyImported_perCard()
    {
        var (db, userId, market) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var axess = await CreateCardAsync(factory, userId, CreditBody);
        var debit = await CreateCardAsync(factory, userId, DebitBody);
        await SendAsync(factory, HttpMethod.Post, "/api/transactions/imports", userId, ImportBody(market, axess));
        const string csv = "Tarih;Açıklama;Tutar\n01.12.2026;Migros;-45,00\n";

        var sameCard = await JsonOf(await SendAsync(factory, HttpMethod.Post, "/api/transactions/imports/preview", userId, content: PreviewContent(csv, axess)));
        var otherCard = await JsonOf(await SendAsync(factory, HttpMethod.Post, "/api/transactions/imports/preview", userId, content: PreviewContent(csv, debit)));

        sameCard.GetProperty("rows")[0].GetProperty("alreadyImported").GetBoolean().Should().BeTrue();
        otherCard.GetProperty("rows")[0].GetProperty("alreadyImported").GetBoolean().Should().BeFalse();
    }
}
