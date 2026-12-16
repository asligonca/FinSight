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
public class TransactionApiTests(PostgresTemplateFixture fixture)
{
    private static WebApplicationFactory<Program> Factory(TestDatabase db) => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseSetting("JWT_SECRET", "dGVzdC1qd3Qtc2VjcmV0LXRlc3Qtand0LXNlY3JldC0xMjM0NTY3OA==");
        b.UseSetting("DB_URL", db.DatabaseUrl);
        b.UseSetting("DB_USERNAME", db.Username);
        b.UseSetting("DB_PASSWORD", db.Password);
        b.UseSetting("FINSIGHT_SCHEMA_VALIDATE", "true");
    });

    private static HttpRequestMessage Request(WebApplicationFactory<Program> factory, HttpMethod method, string url, long userId, string? json = null)
    {
        var request = new HttpRequestMessage(method, url);
        var token = factory.Services.GetRequiredService<IJwtService>().GenerateAccessToken(userId, true);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }
        return request;
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private static Task<long> InsertCategoryAsync(TestDatabase db, long userId, string name, string type = "EXPENSE", bool archived = false, string color = "#F57C00", string icon = "cart")
        => db.ScalarAsync<long>(
            "INSERT INTO categories (user_id, name, type, color, icon, archived_at) VALUES (@u, @n, @t, @c, @i, CASE WHEN @a THEN now() ELSE NULL END) RETURNING id",
            ("u", userId), ("n", name), ("t", type), ("c", color), ("i", icon), ("a", archived));

    private static Task<long> InsertTransactionAsync(TestDatabase db, long userId, long categoryId, string date, decimal amount = 10m, string type = "EXPENSE", string? description = null)
        => db.ScalarAsync<long>(
            "INSERT INTO transactions (user_id, category_id, type, amount, occurred_on, description) VALUES (@u, @c, @t, @a, @d::date, @desc) RETURNING id",
            ("u", userId), ("c", categoryId), ("t", type), ("a", amount), ("d", date), ("desc", (object?)description ?? DBNull.Value));

    private static string NewBody(long categoryId, string type = "EXPENSE", string amount = "125.50", string date = "2026-05-17", string? description = "\"Haftalık market\"")
        => "{\"type\":\"" + type + "\",\"amount\":" + amount + ",\"occurredOn\":\"" + date + "\",\"categoryId\":" + categoryId
           + (description is null ? "" : ",\"description\":" + description) + "}";

    private static async Task<List<long>> IdsAsync(HttpResponseMessage response)
        => (await JsonOf(response)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetInt64()).ToList();

    private async Task<(TestDatabase Db, long UserId, long Expense, long Income)> SeedAsync()
    {
        var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var expense = await InsertCategoryAsync(db, userId, "Market");
        var income = await InsertCategoryAsync(db, userId, "Maaş", "INCOME", color: "#2E7D32", icon: "wallet");
        return (db, userId, expense, income);
    }

    [Fact]
    public async Task Create_returns201WithLocationAndFullResponse()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var client = factory.CreateClient();

        var response = await client.SendAsync(Request(factory, HttpMethod.Post, "/api/transactions", userId, NewBody(expense, description: "\"  Haftalık market  \"")));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await JsonOf(response);
        var id = body.GetProperty("id").GetInt64();
        response.Headers.Location!.ToString().Should().EndWith("/api/transactions/" + id);
        body.GetProperty("type").GetString().Should().Be("EXPENSE");
        body.GetProperty("amount").GetDecimal().Should().Be(125.5m);
        body.GetProperty("occurredOn").GetString().Should().Be("2026-05-17");
        body.GetProperty("categoryId").GetInt64().Should().Be(expense);
        body.GetProperty("categoryName").GetString().Should().Be("Market");
        body.GetProperty("categoryColor").GetString().Should().Be("#F57C00");
        body.GetProperty("categoryIcon").GetString().Should().Be("cart");
        body.GetProperty("categoryArchived").GetBoolean().Should().BeFalse();
        body.GetProperty("description").GetString().Should().Be("Haftalık market");
        body.TryGetProperty("createdAt", out _).Should().BeTrue();
        body.TryGetProperty("updatedAt", out _).Should().BeTrue();

        var fetched = await client.SendAsync(Request(factory, HttpMethod.Get, response.Headers.Location.ToString(), userId));
        fetched.StatusCode.Should().Be(HttpStatusCode.OK);
        (await JsonOf(fetched)).GetProperty("categoryName").GetString().Should().Be("Market");
        (await db.ScalarAsync<decimal>("SELECT amount FROM transactions WHERE id = @i", ("i", id))).Should().Be(125.50m);
    }

    [Fact]
    public async Task Create_blankDescription_isStoredAsNull_andAmountAsStringIsAccepted()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, "/api/transactions", userId, NewBody(expense, amount: "\"1234.56\"", description: "\"   \"")));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await JsonOf(response);
        body.GetProperty("description").ValueKind.Should().Be(JsonValueKind.Null);
        body.GetProperty("amount").GetDecimal().Should().Be(1234.56m);
    }

    [Fact]
    public async Task Create_invalidBody_returns400WithFieldErrors()
    {
        var (db, userId, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, "/api/transactions", userId,
            "{\"type\":\"X\",\"amount\":0,\"occurredOn\":\"1899-12-31\",\"categoryId\":0,\"description\":\"" + new string('a', 201) + "\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await JsonOf(response)).GetProperty("errors");
        errors.GetProperty("type")[0].GetString().Should().Be("Type must be INCOME or EXPENSE");
        errors.GetProperty("amount")[0].GetString().Should().Be("Amount must be greater than 0");
        errors.GetProperty("occurredOn")[0].GetString().Should().Be("Date must be on or after 1900-01-01");
        errors.GetProperty("categoryId")[0].GetString().Should().Be("Must be a positive integer");
        errors.GetProperty("description")[0].GetString().Should().Be("Description must be at most 200 characters");
        (await db.ScalarAsync<int>("SELECT count(*)::int FROM transactions")).Should().Be(0);
    }

    [Fact]
    public async Task Create_withoutType_returns400()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, "/api/transactions", userId,
            "{\"amount\":5,\"occurredOn\":\"2026-05-17\",\"categoryId\":" + expense + "}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(response)).GetProperty("errors").GetProperty("type")[0].GetString().Should().Be("Type is required");
    }

    [Fact]
    public async Task Create_otherUsersCategory_returns400CategoryNotFoundOnCategoryId()
    {
        var (db, userId, _, _) = await SeedAsync();
        await using var _db = db;
        var strangerId = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        var foreign = await InsertCategoryAsync(db, strangerId, "Market");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, "/api/transactions", userId, NewBody(foreign)));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(response)).GetProperty("errors").GetProperty("categoryId")[0].GetString().Should().Be("Category not found");
        (await db.ScalarAsync<int>("SELECT count(*)::int FROM transactions")).Should().Be(0);
    }

    [Fact]
    public async Task Create_missingCategory_returns400CategoryNotFound()
    {
        var (db, userId, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, "/api/transactions", userId, NewBody(999_999)));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(response)).GetProperty("errors").GetProperty("categoryId")[0].GetString().Should().Be("Category not found");
    }

    [Fact]
    public async Task Create_typeDifferentFromCategory_returns400TypeMismatch()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, "/api/transactions", userId, NewBody(expense, type: "INCOME")));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"Transaction type must match the category type\",\"status\":400,\"title\":\"Category Type Mismatch\",\"code\":\"CATEGORY_TYPE_MISMATCH\"}");
        (await db.ScalarAsync<int>("SELECT count(*)::int FROM transactions")).Should().Be(0);
    }

    [Fact]
    public async Task Create_archivedCategory_returns400Archived()
    {
        var (db, userId, _, _) = await SeedAsync();
        await using var _db = db;
        var archived = await InsertCategoryAsync(db, userId, "Eski", archived: true);
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, "/api/transactions", userId, NewBody(archived)));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"Category is archived\",\"status\":400,\"title\":\"Category Archived\",\"code\":\"CATEGORY_ARCHIVED\"}");
    }

    [Fact]
    public async Task Update_changesOnlySentFields()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        var id = await InsertTransactionAsync(db, userId, expense, "2026-05-17", 10m, description: "eski");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Patch, "/api/transactions/" + id, userId, "{\"amount\":\"22.75\",\"occurredOn\":\"2026-06-01\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await JsonOf(response);
        body.GetProperty("amount").GetDecimal().Should().Be(22.75m);
        body.GetProperty("occurredOn").GetString().Should().Be("2026-06-01");
        body.GetProperty("description").GetString().Should().Be("eski");
        body.GetProperty("categoryName").GetString().Should().Be("Market");
        (await db.ScalarAsync<decimal>("SELECT amount FROM transactions WHERE id = @i", ("i", id))).Should().Be(22.75m);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"   \"")]
    public async Task Update_nullOrBlankDescription_clearsIt(string description)
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        var id = await InsertTransactionAsync(db, userId, expense, "2026-05-17", description: "eski");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Patch, "/api/transactions/" + id, userId, "{\"description\":" + description + "}"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await db.ScalarAsync<string?>("SELECT description FROM transactions WHERE id = @i", ("i", id))).Should().BeNull();
    }

    [Fact]
    public async Task Update_typeAndCategoryTogether_movesTheTransaction()
    {
        var (db, userId, expense, income) = await SeedAsync();
        await using var _db = db;
        var id = await InsertTransactionAsync(db, userId, expense, "2026-05-17");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Patch, "/api/transactions/" + id, userId, "{\"type\":\"INCOME\",\"categoryId\":" + income + "}"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await JsonOf(response);
        body.GetProperty("type").GetString().Should().Be("INCOME");
        body.GetProperty("categoryName").GetString().Should().Be("Maaş");
        body.GetProperty("categoryIcon").GetString().Should().Be("wallet");
    }

    [Fact]
    public async Task Update_onlyTypeWithCategoryOfOtherType_returns400TypeMismatch()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        var id = await InsertTransactionAsync(db, userId, expense, "2026-05-17");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Patch, "/api/transactions/" + id, userId, "{\"type\":\"INCOME\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(response)).GetProperty("code").GetString().Should().Be("CATEGORY_TYPE_MISMATCH");
        (await db.ScalarAsync<string>("SELECT type FROM transactions WHERE id = @i", ("i", id))).Should().Be("EXPENSE");
    }

    [Fact]
    public async Task Update_movingToArchivedCategory_returns400Archived()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        var archived = await InsertCategoryAsync(db, userId, "Eski", archived: true);
        var id = await InsertTransactionAsync(db, userId, expense, "2026-05-17");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Patch, "/api/transactions/" + id, userId, "{\"categoryId\":" + archived + "}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(response)).GetProperty("code").GetString().Should().Be("CATEGORY_ARCHIVED");
    }

    [Fact]
    public async Task Update_movingToOtherUsersCategory_returns400CategoryNotFound()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        var strangerId = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        var foreign = await InsertCategoryAsync(db, strangerId, "Market");
        var id = await InsertTransactionAsync(db, userId, expense, "2026-05-17");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Patch, "/api/transactions/" + id, userId, "{\"categoryId\":" + foreign + "}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(response)).GetProperty("errors").GetProperty("categoryId")[0].GetString().Should().Be("Category not found");
    }

    [Fact]
    public async Task Update_amountOfTransactionWhoseCategoryWasArchivedLater_stillWorks()
    {
        var (db, userId, _, _) = await SeedAsync();
        await using var _db = db;
        var archived = await InsertCategoryAsync(db, userId, "Eski", color: "#112233", icon: "gift");
        var id = await InsertTransactionAsync(db, userId, archived, "2026-05-17");
        await db.ExecuteAsync("UPDATE categories SET archived_at=now() WHERE id=@id", ("id", archived));
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Patch, "/api/transactions/" + id, userId, "{\"amount\":77}"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await JsonOf(response);
        body.GetProperty("amount").GetDecimal().Should().Be(77m);
        body.GetProperty("categoryArchived").GetBoolean().Should().BeTrue();
        body.GetProperty("categoryName").GetString().Should().Be("Eski");
    }

    [Fact]
    public async Task Update_emptyBodyOrUnknownField_returns400()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        var id = await InsertTransactionAsync(db, userId, expense, "2026-05-17");
        await using var factory = Factory(db);
        var client = factory.CreateClient();

        var empty = await client.SendAsync(Request(factory, HttpMethod.Patch, "/api/transactions/" + id, userId, "{}"));
        var unknown = await client.SendAsync(Request(factory, HttpMethod.Patch, "/api/transactions/" + id, userId, "{\"createdAt\":\"2020-01-01\"}"));

        empty.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(empty)).GetProperty("errors").GetProperty("body")[0].GetString().Should().Be("At least one field is required");
        unknown.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(unknown)).GetProperty("errors").GetProperty("createdAt")[0].GetString().Should().Be("Field is unknown or cannot be updated here");
    }

    [Fact]
    public async Task Delete_removesTheTransaction()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        var id = await InsertTransactionAsync(db, userId, expense, "2026-05-17");
        await using var factory = Factory(db);
        var client = factory.CreateClient();

        var response = await client.SendAsync(Request(factory, HttpMethod.Delete, "/api/transactions/" + id, userId));
        var again = await client.SendAsync(Request(factory, HttpMethod.Get, "/api/transactions/" + id, userId));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        again.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await db.ScalarAsync<int>("SELECT count(*)::int FROM transactions")).Should().Be(0);
    }

    [Fact]
    public async Task OtherUsersTransaction_returns404OnGetPatchDelete_andIsNotChanged()
    {
        var (db, ownerId, expense, _) = await SeedAsync();
        await using var _db = db;
        var strangerId = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        var id = await InsertTransactionAsync(db, ownerId, expense, "2026-05-17", 10m);
        await using var factory = Factory(db);
        var client = factory.CreateClient();
        var url = "/api/transactions/" + id;

        var responses = new[]
        {
            await client.SendAsync(Request(factory, HttpMethod.Get, url, strangerId)),
            await client.SendAsync(Request(factory, HttpMethod.Patch, url, strangerId, "{\"amount\":99}")),
            await client.SendAsync(Request(factory, HttpMethod.Delete, url, strangerId)),
        };

        foreach (var response in responses)
        {
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await response.Content.ReadAsStringAsync()).Should().Be(
                "{\"detail\":\"Transaction not found\",\"status\":404,\"title\":\"Not Found\",\"code\":\"TRANSACTION_NOT_FOUND\"}");
        }
        (await db.ScalarAsync<decimal>("SELECT amount FROM transactions WHERE id = @i", ("i", id))).Should().Be(10m);
    }

    [Fact]
    public async Task List_neverShowsAnotherUsersTransactions()
    {
        var (db, ownerId, expense, _) = await SeedAsync();
        await using var _db = db;
        var strangerId = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        await InsertTransactionAsync(db, ownerId, expense, "2026-05-17");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Get, "/api/transactions", strangerId));

        var body = await JsonOf(response);
        body.GetProperty("items").GetArrayLength().Should().Be(0);
        body.GetProperty("totalCount").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task List_defaultsAndShape()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        await InsertTransactionAsync(db, userId, expense, "2026-05-17", 5m, description: "a");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Get, "/api/transactions", userId));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await JsonOf(response);
        body.GetProperty("page").GetInt32().Should().Be(1);
        body.GetProperty("pageSize").GetInt32().Should().Be(20);
        body.GetProperty("totalCount").GetInt32().Should().Be(1);
        var item = body.GetProperty("items")[0];
        item.GetProperty("categoryName").GetString().Should().Be("Market");
        item.GetProperty("categoryColor").GetString().Should().Be("#F57C00");
        item.GetProperty("categoryIcon").GetString().Should().Be("cart");
        item.GetProperty("categoryArchived").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task List_filtersByEachParameterAlone()
    {
        var (db, userId, expense, income) = await SeedAsync();
        await using var _db = db;
        var t1 = await InsertTransactionAsync(db, userId, expense, "2026-05-01", description: "Kira ödemesi");
        var t2 = await InsertTransactionAsync(db, userId, expense, "2026-05-10", description: "Market");
        var t3 = await InsertTransactionAsync(db, userId, income, "2026-05-20", 100m, "INCOME", "Maaş");
        var t4 = await InsertTransactionAsync(db, userId, expense, "2026-06-01");
        await using var factory = Factory(db);
        var client = factory.CreateClient();

        async Task<List<long>> Ids(string query) => await IdsAsync(await client.SendAsync(Request(factory, HttpMethod.Get, "/api/transactions" + query, userId)));

        (await Ids("?from=2026-05-10")).Should().Equal(t4, t3, t2);
        (await Ids("?to=2026-05-10")).Should().Equal(t2, t1);
        (await Ids("?from=2026-05-10&to=2026-05-20")).Should().Equal(t3, t2);
        (await Ids("?type=INCOME")).Should().Equal(t3);
        (await Ids("?type=EXPENSE")).Should().Equal(t4, t2, t1);
        (await Ids("?categoryId=" + income)).Should().Equal(t3);
        (await Ids("?q=kira")).Should().Equal(t1);
    }

    [Fact]
    public async Task List_combinedFilters_areAnded()
    {
        var (db, userId, expense, income) = await SeedAsync();
        await using var _db = db;
        await InsertTransactionAsync(db, userId, expense, "2026-05-01", description: "market bir");
        var match = await InsertTransactionAsync(db, userId, expense, "2026-05-10", description: "Market iki");
        await InsertTransactionAsync(db, userId, expense, "2026-06-10", description: "market üç");
        await InsertTransactionAsync(db, userId, income, "2026-05-10", 10m, "INCOME", "market gelir");
        await InsertTransactionAsync(db, userId, expense, "2026-05-10", description: "kira");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Get,
            $"/api/transactions?from=2026-05-05&to=2026-05-31&type=EXPENSE&categoryId={expense}&q=MARKET", userId));

        (await IdsAsync(response)).Should().Equal(match);
    }

    [Fact]
    public async Task List_pagination_reportsTotalCountAndLastPage()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        var ids = new List<long>();
        for (var day = 1; day <= 5; day++)
        {
            ids.Add(await InsertTransactionAsync(db, userId, expense, $"2026-05-{day:00}"));
        }
        ids.Reverse();
        await using var factory = Factory(db);
        var client = factory.CreateClient();

        var first = await JsonOf(await client.SendAsync(Request(factory, HttpMethod.Get, "/api/transactions?page=1&pageSize=2", userId)));
        var last = await JsonOf(await client.SendAsync(Request(factory, HttpMethod.Get, "/api/transactions?page=3&pageSize=2", userId)));
        var beyond = await JsonOf(await client.SendAsync(Request(factory, HttpMethod.Get, "/api/transactions?page=4&pageSize=2", userId)));

        first.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetInt64()).Should().Equal(ids[0], ids[1]);
        first.GetProperty("totalCount").GetInt32().Should().Be(5);
        first.GetProperty("page").GetInt32().Should().Be(1);
        first.GetProperty("pageSize").GetInt32().Should().Be(2);
        last.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetInt64()).Should().Equal(ids[4]);
        last.GetProperty("totalCount").GetInt32().Should().Be(5);
        beyond.GetProperty("items").GetArrayLength().Should().Be(0);
        beyond.GetProperty("totalCount").GetInt32().Should().Be(5);
    }

    [Fact]
    public async Task List_sameDate_isOrderedByIdDescending_andNewerDatesFirst()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        var a = await InsertTransactionAsync(db, userId, expense, "2026-05-10");
        var b = await InsertTransactionAsync(db, userId, expense, "2026-05-10");
        var older = await InsertTransactionAsync(db, userId, expense, "2026-05-01");
        var newer = await InsertTransactionAsync(db, userId, expense, "2026-05-20");
        var c = await InsertTransactionAsync(db, userId, expense, "2026-05-10");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Get, "/api/transactions", userId));

        (await IdsAsync(response)).Should().Equal(newer, c, b, a, older);
    }

    [Fact]
    public async Task List_search_isCaseInsensitiveAndTreatsWildcardsLiterally()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        var percent = await InsertTransactionAsync(db, userId, expense, "2026-05-01", description: "İndirim %50 kampanya");
        var underscore = await InsertTransactionAsync(db, userId, expense, "2026-05-02", description: "dosya_adı");
        var backslash = await InsertTransactionAsync(db, userId, expense, "2026-05-03", description: "yol\\dizin");
        var plain = await InsertTransactionAsync(db, userId, expense, "2026-05-04", description: "Kahve KEYFİ");
        await InsertTransactionAsync(db, userId, expense, "2026-05-05", description: null);
        await using var factory = Factory(db);
        var client = factory.CreateClient();

        async Task<List<long>> Ids(string q) => await IdsAsync(await client.SendAsync(Request(factory, HttpMethod.Get, "/api/transactions?q=" + Uri.EscapeDataString(q), userId)));

        (await Ids("kahve")).Should().Equal(plain);
        (await Ids("KAHVE ke")).Should().Equal(plain);
        (await Ids("%")).Should().Equal(percent);
        (await Ids("%50")).Should().Equal(percent);
        (await Ids("_")).Should().Equal(underscore);
        (await Ids("o_s")).Should().BeEmpty();
        (await Ids("\\")).Should().Equal(backslash);
        (await Ids("   ")).Should().HaveCount(5);
    }

    [Fact]
    public async Task List_invalidQuery_returns400WithFieldErrors()
    {
        var (db, userId, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Get,
            "/api/transactions?from=2026-02-01&to=2026-01-01&type=x&categoryId=0&page=0&pageSize=101&q=" + new string('a', 101), userId));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await JsonOf(response)).GetProperty("errors");
        errors.GetProperty("from")[0].GetString().Should().Be("Must be on or before 'to'");
        errors.GetProperty("type")[0].GetString().Should().Be("Type must be INCOME or EXPENSE");
        errors.GetProperty("categoryId")[0].GetString().Should().Be("Must be a positive integer");
        errors.GetProperty("page")[0].GetString().Should().Be("Page must be a positive integer");
        errors.GetProperty("pageSize")[0].GetString().Should().Be("Page size must be between 1 and 100");
        errors.GetProperty("q")[0].GetString().Should().Be("Search must be at most 100 characters");
    }

    [Fact]
    public async Task List_archivedCategoryTransactions_stillShowNameAndColor()
    {
        var (db, userId, _, _) = await SeedAsync();
        await using var _db = db;
        var archived = await InsertCategoryAsync(db, userId, "Eski kategori", color: "#112233", icon: "gift");
        await InsertTransactionAsync(db, userId, archived, "2026-05-17");
        await db.ExecuteAsync("UPDATE categories SET archived_at=now() WHERE id=@id", ("id", archived));
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Get, "/api/transactions", userId));

        var item = (await JsonOf(response)).GetProperty("items")[0];
        item.GetProperty("categoryName").GetString().Should().Be("Eski kategori");
        item.GetProperty("categoryColor").GetString().Should().Be("#112233");
        item.GetProperty("categoryIcon").GetString().Should().Be("gift");
        item.GetProperty("categoryArchived").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task DeleteCategoryWithTransaction_returns409InUse()
    {
        var (db, userId, expense, _) = await SeedAsync();
        await using var _db = db;
        await InsertTransactionAsync(db, userId, expense, "2026-05-17");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Delete, "/api/categories/" + expense, userId));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await JsonOf(response)).GetProperty("code").GetString().Should().Be("CATEGORY_IN_USE");
        (await db.ScalarAsync<int>("SELECT count(*)::int FROM categories WHERE id = @i", ("i", expense))).Should().Be(1);
    }

    [Theory]
    [InlineData("GET", "/api/transactions")]
    [InlineData("GET", "/api/transactions/1")]
    [InlineData("POST", "/api/transactions")]
    [InlineData("PATCH", "/api/transactions/1")]
    [InlineData("DELETE", "/api/transactions/1")]
    public async Task WithoutToken_returns401(string method, string url)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), url));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
