using System.Net;
using System.Text.Json;
using FinSight.IntegrationTests.Support;
using FinSight.IntegrationTests.Users;
using static FinSight.IntegrationTests.Finance.CardApiTests;

namespace FinSight.IntegrationTests.Finance;

[Collection(DatabaseCollection.Name)]
public class CardSecurityTests(PostgresTemplateFixture fixture)
{
    private async Task<(TestDatabase Db, long Alice, long Bob, long AliceCard, long BobMarket)> SeedAsync()
    {
        var db = await fixture.CreateDatabaseAsync();
        var alice = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var bob = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        var aliceMarket = await InsertCategoryAsync(db, alice);
        var bobMarket = await InsertCategoryAsync(db, bob);
        var aliceCard = await InsertCardAsync(db, alice);
        await db.ExecuteAsync(
            "INSERT INTO transactions (user_id, category_id, type, amount, occurred_on, card_id) VALUES (@u, @c, 'EXPENSE', 99, DATE '2026-05-17', @k)",
            ("u", alice), ("c", aliceMarket), ("k", aliceCard));
        return (db, alice, bob, aliceCard, bobMarket);
    }

    private static async Task<string> CardSnapshotAsync(TestDatabase db, long cardId)
        => (await db.ScalarAsync<string>("SELECT to_jsonb(c)::text FROM cards c WHERE id = @id", ("id", cardId)))!;

    [Theory]
    [InlineData("GET", "/api/cards")]
    [InlineData("GET", "/api/cards/1")]
    [InlineData("POST", "/api/cards")]
    [InlineData("PATCH", "/api/cards/1")]
    public async Task WithoutToken_returns401(string method, string url)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var factory = Factory(db);
        var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (method is "POST" or "PATCH")
        {
            request.Content = new StringContent(CreditBody, System.Text.Encoding.UTF8, "application/json");
        }

        var response = await factory.CreateClient().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task OtherUser_cannotReadOrUpdateCard_andGets404()
    {
        var (db, _, bob, aliceCard, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var before = await CardSnapshotAsync(db, aliceCard);

        var get = await SendAsync(factory, HttpMethod.Get, "/api/cards/" + aliceCard, bob);
        var patch = await SendAsync(factory, HttpMethod.Patch, "/api/cards/" + aliceCard, bob, """{"name":"Çalındı","availableLimit":0}""");

        get.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await JsonOf(get)).GetProperty("code").GetString().Should().Be("CARD_NOT_FOUND");
        patch.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await JsonOf(patch)).GetProperty("code").GetString().Should().Be("CARD_NOT_FOUND");
        (await CardSnapshotAsync(db, aliceCard)).Should().Be(before);
    }

    [Fact]
    public async Task List_returnsOnlyOwnCards()
    {
        var (db, alice, bob, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        await CreateCardAsync(factory, bob, DebitBody);

        var bobCards = await JsonOf(await SendAsync(factory, HttpMethod.Get, "/api/cards", bob));
        var aliceCards = await JsonOf(await SendAsync(factory, HttpMethod.Get, "/api/cards", alice));

        bobCards.EnumerateArray().Select(c => c.GetProperty("name").GetString()).Should().Equal("Vadesiz");
        aliceCards.EnumerateArray().Select(c => c.GetProperty("name").GetString()).Should().Equal("Axess");
    }

    [Fact]
    public async Task OtherUser_cannotAttachCardToOwnTransaction()
    {
        var (db, _, bob, aliceCard, bobMarket) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var create = await SendAsync(factory, HttpMethod.Post, "/api/transactions", bob,
            "{\"type\":\"EXPENSE\",\"amount\":10,\"occurredOn\":\"2026-05-17\",\"categoryId\":" + bobMarket + ",\"cardId\":" + aliceCard + "}");
        var own = await JsonOf(await SendAsync(factory, HttpMethod.Post, "/api/transactions", bob,
            "{\"type\":\"EXPENSE\",\"amount\":10,\"occurredOn\":\"2026-05-17\",\"categoryId\":" + bobMarket + "}"));
        var patch = await SendAsync(factory, HttpMethod.Patch, "/api/transactions/" + own.GetProperty("id").GetInt64(), bob, "{\"cardId\":" + aliceCard + "}");

        create.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(create)).GetProperty("errors").GetProperty("cardId")[0].GetString().Should().Be("Card not found");
        patch.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(patch)).GetProperty("errors").GetProperty("cardId")[0].GetString().Should().Be("Card not found");
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions WHERE user_id = @u AND card_id IS NOT NULL", ("u", bob))).Should().Be(0);
    }

    [Fact]
    public async Task OtherUser_cardFilter_returnsNothing()
    {
        var (db, _, bob, aliceCard, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await JsonOf(await SendAsync(factory, HttpMethod.Get, "/api/transactions?cardId=" + aliceCard, bob));

        response.GetProperty("totalCount").GetInt32().Should().Be(0);
        response.GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task OtherUser_cannotImportOntoCard()
    {
        var (db, _, bob, aliceCard, bobMarket) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var preview = await SendAsync(factory, HttpMethod.Post, "/api/transactions/imports/preview", bob,
            content: PreviewContent("Tarih;Açıklama;Tutar\n01.12.2026;Migros;-45,00\n", aliceCard));
        var confirm = await SendAsync(factory, HttpMethod.Post, "/api/transactions/imports", bob, ImportBody(bobMarket, aliceCard));

        preview.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(preview)).GetProperty("errors").GetProperty("cardId")[0].GetString().Should().Be("Card not found");
        confirm.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(confirm)).GetProperty("errors").GetProperty("cardId")[0].GetString().Should().Be("Card not found");
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions WHERE user_id = @u", ("u", bob))).Should().Be(0);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transaction_imports")).Should().Be(0);
    }

    [Theory]
    [InlineData("userId")]
    [InlineData("id")]
    [InlineData("usedAmount")]
    [InlineData("usagePercent")]
    [InlineData("currentBalance")]
    [InlineData("currentAvailableLimit")]
    [InlineData("amountsUpdatedAt")]
    [InlineData("createdAt")]
    [InlineData("cardNumber")]
    [InlineData("cvv")]
    [InlineData("pin")]
    public async Task ServerOwnedOrSensitiveFields_areRejected(string field)
    {
        var (db, alice, bob, aliceCard, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var before = await CardSnapshotAsync(db, aliceCard);
        var extra = ",\"" + field + "\":\"" + alice + "\"}";

        var create = await SendAsync(factory, HttpMethod.Post, "/api/cards", bob, DebitBody[..^1] + extra);
        var patch = await SendAsync(factory, HttpMethod.Patch, "/api/cards/" + aliceCard, alice, "{\"name\":\"Yeni\"" + extra);

        create.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(create)).GetProperty("errors").TryGetProperty(field, out _).Should().BeTrue();
        patch.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CardSnapshotAsync(db, aliceCard)).Should().Be(before);
        (await db.ScalarAsync<long>("SELECT count(*) FROM cards WHERE user_id = @u", ("u", bob))).Should().Be(0);
    }

    [Fact]
    public async Task Responses_containNoCardNumberCvvOrPin()
    {
        var (db, alice, _, aliceCard, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var body = await JsonOf(await SendAsync(factory, HttpMethod.Get, "/api/cards/" + aliceCard, alice));

        body.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(
            ["id", "type", "name", "bankName", "lastFour", "color", "balance", "creditLimit", "availableLimit", "usedAmount", "usagePercent", "amountsUpdatedAt", "createdAt", "updatedAt", "currentBalance", "currentAvailableLimit", "changeSinceUpdate", "transactionsSinceUpdate", "spentThisMonth"]);
    }

    [Theory]
    [InlineData("""{"type":"DEBIT","name":"A","bankName":"B","color":"#000000","balance":10000000000000}""", "balance")]
    [InlineData("""{"type":"DEBIT","name":"A","bankName":"B","color":"#000000","balance":"1e5"}""", "balance")]
    [InlineData("""{"type":"DEBIT","name":"A","bankName":"B","color":"#000000","balance":1,"lastFour":"1234567812345678"}""", "lastFour")]
    [InlineData("""{"type":"DEBIT","name":"A","bankName":"B","color":"#000000","balance":1,"lastFour":1234}""", "lastFour")]
    [InlineData("""{"type":"DEBIT","name":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","bankName":"B","color":"#000000","balance":1}""", "name")]
    public async Task MalformedInput_returns400(string json, string field)
    {
        var (db, alice, _, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await SendAsync(factory, HttpMethod.Post, "/api/cards", alice, json);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(response)).GetProperty("errors").TryGetProperty(field, out _).Should().BeTrue();
    }

    [Fact]
    public async Task HtmlInName_isStoredAndReturnedAsPlainText()
    {
        var (db, alice, _, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await SendAsync(factory, HttpMethod.Post, "/api/cards", alice,
            """{"type":"DEBIT","name":"<script>alert(1)</script>","bankName":"B","color":"#000000","balance":1}""");

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        (await JsonOf(response)).GetProperty("name").GetString().Should().Be("<script>alert(1)</script>");
    }

    [Fact]
    public async Task UsersWithoutCards_keepWorkingAsBefore()
    {
        var (db, _, bob, _, bobMarket) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var create = await SendAsync(factory, HttpMethod.Post, "/api/transactions", bob,
            "{\"type\":\"EXPENSE\",\"amount\":10,\"occurredOn\":\"2026-05-17\",\"categoryId\":" + bobMarket + "}");
        var import = await SendAsync(factory, HttpMethod.Post, "/api/transactions/imports", bob, ImportBody(bobMarket, null));

        create.StatusCode.Should().Be(HttpStatusCode.Created);
        (await JsonOf(create)).GetProperty("cardId").ValueKind.Should().Be(JsonValueKind.Null);
        import.StatusCode.Should().Be(HttpStatusCode.Created);
    }
}
