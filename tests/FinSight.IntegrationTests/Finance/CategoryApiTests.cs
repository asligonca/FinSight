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
public class CategoryApiTests(PostgresTemplateFixture fixture)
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

    private static Task<long> InsertCategoryAsync(TestDatabase db, long userId, string name, string type = "EXPENSE", bool archived = false)
        => db.ScalarAsync<long>(
            "INSERT INTO categories (user_id, name, type, color, icon, archived_at) VALUES (@u, @n, @t, '#F57C00', 'cart', CASE WHEN @a THEN now() ELSE NULL END) RETURNING id",
            ("u", userId), ("n", name), ("t", type), ("a", archived));

    private static Task<int> CountCategoriesAsync(TestDatabase db, long userId)
        => db.ScalarAsync<int>("SELECT count(*)::int FROM categories WHERE user_id = @u", ("u", userId));

    private const string NewBody = "{\"name\":\"Spor\",\"type\":\"EXPENSE\",\"color\":\"#1e88e5\",\"icon\":\"ball\"}";

    [Fact]
    public async Task List_firstCall_createsTheTwelveDefaultsOnce()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        await using var factory = Factory(db);
        var client = factory.CreateClient();

        var first = await client.SendAsync(Request(factory, HttpMethod.Get, "/api/categories", userId));
        var second = await client.SendAsync(Request(factory, HttpMethod.Get, "/api/categories", userId));

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        var items = (await JsonOf(first)).EnumerateArray().ToList();
        items.Should().HaveCount(12);
        items.Take(3).Select(i => i.GetProperty("name").GetString()).Should().Equal("Diğer", "Ek gelir", "Maaş");
        items.Take(3).Select(i => i.GetProperty("type").GetString()).Should().OnlyContain(t => t == "INCOME");
        items[0].GetProperty("archived").GetBoolean().Should().BeFalse();
        items[0].GetProperty("icon").GetString().Should().Be("dots");
        items[0].GetProperty("color").GetString().Should().Be("#7CB342");
        (await JsonOf(second)).GetArrayLength().Should().Be(12);
        (await CountCategoriesAsync(db, userId)).Should().Be(12);
    }

    [Fact]
    public async Task List_fiveParallelFirstCalls_stillCreateExactlyTwelve()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        await using var factory = Factory(db);
        var client = factory.CreateClient();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => client.SendAsync(Request(factory, HttpMethod.Get, "/api/categories", userId))));

        responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK);
        foreach (var response in responses)
        {
            (await JsonOf(response)).GetArrayLength().Should().Be(12);
        }
        (await CountCategoriesAsync(db, userId)).Should().Be(12);
    }

    [Fact]
    public async Task List_userWithOnlyAnArchivedCategory_isNotSeeded()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        await InsertCategoryAsync(db, userId, "Eski", archived: true);
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Get, "/api/categories", userId));

        (await JsonOf(response)).GetArrayLength().Should().Be(0);
        (await CountCategoriesAsync(db, userId)).Should().Be(1);
    }

    [Fact]
    public async Task List_filtersByTypeAndArchived()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        await InsertCategoryAsync(db, userId, "Gelir A", "INCOME");
        await InsertCategoryAsync(db, userId, "Gider A");
        await InsertCategoryAsync(db, userId, "Gider Arşiv", archived: true);
        await using var factory = Factory(db);
        var client = factory.CreateClient();

        var expense = await JsonOf(await client.SendAsync(Request(factory, HttpMethod.Get, "/api/categories?type=EXPENSE", userId)));
        var all = await JsonOf(await client.SendAsync(Request(factory, HttpMethod.Get, "/api/categories?includeArchived=true", userId)));
        var income = await JsonOf(await client.SendAsync(Request(factory, HttpMethod.Get, "/api/categories?type=INCOME&includeArchived=true", userId)));

        expense.EnumerateArray().Select(i => i.GetProperty("name").GetString()).Should().Equal("Gider A");
        all.EnumerateArray().Select(i => i.GetProperty("name").GetString()).Should().Equal("Gelir A", "Gider A", "Gider Arşiv");
        all[2].GetProperty("archived").GetBoolean().Should().BeTrue();
        income.EnumerateArray().Select(i => i.GetProperty("name").GetString()).Should().Equal("Gelir A");
    }

    [Fact]
    public async Task List_invalidQuery_returns400()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Get, "/api/categories?type=x&includeArchived=maybe", userId));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await JsonOf(response)).GetProperty("errors");
        errors.GetProperty("type")[0].GetString().Should().Be("Type must be INCOME or EXPENSE");
        errors.GetProperty("includeArchived")[0].GetString().Should().Be("Must be true or false");
    }

    [Fact]
    public async Task Create_returns201WithLocationAndStoresUpperCaseColor()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        await using var factory = Factory(db);
        var client = factory.CreateClient();

        var response = await client.SendAsync(Request(factory, HttpMethod.Post, "/api/categories", userId, NewBody));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var json = await JsonOf(response);
        var id = json.GetProperty("id").GetInt64();
        response.Headers.Location!.ToString().Should().EndWith("/api/categories/" + id);
        json.GetProperty("name").GetString().Should().Be("Spor");
        json.GetProperty("type").GetString().Should().Be("EXPENSE");
        json.GetProperty("color").GetString().Should().Be("#1E88E5");
        json.GetProperty("icon").GetString().Should().Be("ball");
        json.GetProperty("archived").GetBoolean().Should().BeFalse();
        json.TryGetProperty("createdAt", out _).Should().BeTrue();

        var fetched = await client.SendAsync(Request(factory, HttpMethod.Get, response.Headers.Location.ToString(), userId));
        fetched.StatusCode.Should().Be(HttpStatusCode.OK);
        (await JsonOf(fetched)).GetProperty("id").GetInt64().Should().Be(id);
    }

    [Theory]
    [InlineData("Market", "  MARKET ")]
    [InlineData("İstanbul", "istanbul")]
    [InlineData("MIGROS", "Migros")]
    public async Task Create_duplicateName_isCaseInsensitive_returns409NameTaken(string existing, string incoming)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        await InsertCategoryAsync(db, userId, existing);
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, "/api/categories", userId,
            JsonSerializer.Serialize(new { name = incoming, type = "EXPENSE", color = "#112233", icon = "cart" })));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"A category with this name already exists\",\"status\":409,\"title\":\"Category Conflict\",\"code\":\"CATEGORY_NAME_TAKEN\"}");
    }

    [Fact]
    public async Task Create_sameNameInOtherTypeOrOtherUser_isAllowed()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var otherId = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        await InsertCategoryAsync(db, otherId, "Spor");
        await InsertCategoryAsync(db, userId, "Spor", "INCOME");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, "/api/categories", userId, NewBody));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Create_archivedNameCanBeReused()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        await InsertCategoryAsync(db, userId, "Spor", archived: true);
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, "/api/categories", userId, NewBody));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Create_invalidBody_returns400WithEveryMessage()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, "/api/categories", userId,
            "{\"name\":\"\",\"type\":\"X\",\"color\":\"red\",\"icon\":\"rocket\",\"foo\":1}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await JsonOf(response)).GetProperty("errors");
        errors.GetProperty("name")[0].GetString().Should().Be("Name is required");
        errors.GetProperty("type")[0].GetString().Should().Be("Type must be INCOME or EXPENSE");
        errors.GetProperty("color")[0].GetString().Should().Be("Color must be in #RRGGBB format");
        errors.GetProperty("icon")[0].GetString().Should().Be("Icon is not supported");
        errors.GetProperty("foo")[0].GetString().Should().Be("Field is unknown or cannot be updated here");
        (await CountCategoriesAsync(db, userId)).Should().Be(0);
    }

    [Fact]
    public async Task Get_returnsTheCategory()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var id = await InsertCategoryAsync(db, userId, "Market");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Get, "/api/categories/" + id, userId));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await JsonOf(response)).GetProperty("name").GetString().Should().Be("Market");
    }

    [Fact]
    public async Task Patch_updatesOnlySentFields()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var id = await InsertCategoryAsync(db, userId, "Market");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Patch, "/api/categories/" + id, userId,
            "{\"name\":\" Gıda   market \",\"icon\":\"gift\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = await JsonOf(response);
        json.GetProperty("name").GetString().Should().Be("Gıda market");
        json.GetProperty("icon").GetString().Should().Be("gift");
        json.GetProperty("color").GetString().Should().Be("#F57C00");
        (await db.ScalarAsync<string>("SELECT name FROM categories WHERE id = @i", ("i", id))).Should().Be("Gıda market");
    }

    [Fact]
    public async Task Patch_renameToExistingName_returns409NameTaken()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        await InsertCategoryAsync(db, userId, "Kira");
        var id = await InsertCategoryAsync(db, userId, "Market");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Patch, "/api/categories/" + id, userId, "{\"name\":\"kira\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await JsonOf(response)).GetProperty("code").GetString().Should().Be("CATEGORY_NAME_TAKEN");
        (await db.ScalarAsync<string>("SELECT name FROM categories WHERE id = @i", ("i", id))).Should().Be("Market");
    }

    [Theory]
    [InlineData("{\"type\":\"INCOME\"}", "type", "Field is unknown or cannot be updated here")]
    [InlineData("{\"foo\":1}", "foo", "Field is unknown or cannot be updated here")]
    [InlineData("{}", "body", "At least one field is required")]
    [InlineData("{\"color\":\"nope\"}", "color", "Color must be in #RRGGBB format")]
    [InlineData("{\"name\":7}", "name", "Must be a string")]
    public async Task Patch_invalidBody_returns400(string body, string field, string message)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var id = await InsertCategoryAsync(db, userId, "Market");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Patch, "/api/categories/" + id, userId, body));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(response)).GetProperty("errors").GetProperty(field)[0].GetString().Should().Be(message);
        (await db.ScalarAsync<string>("SELECT type FROM categories WHERE id = @i", ("i", id))).Should().Be("EXPENSE");
    }

    [Fact]
    public async Task Archive_returns204_isIdempotent_andKeepsTheFirstTime()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var id = await InsertCategoryAsync(db, userId, "Market");
        await using var factory = Factory(db);
        var client = factory.CreateClient();

        var first = await client.SendAsync(Request(factory, HttpMethod.Post, $"/api/categories/{id}/archive", userId));
        var firstTime = await db.ScalarAsync<DateTime?>("SELECT archived_at FROM categories WHERE id = @i", ("i", id));
        var second = await client.SendAsync(Request(factory, HttpMethod.Post, $"/api/categories/{id}/archive", userId));

        first.StatusCode.Should().Be(HttpStatusCode.NoContent);
        second.StatusCode.Should().Be(HttpStatusCode.NoContent);
        firstTime.Should().NotBeNull();
        (await db.ScalarAsync<DateTime?>("SELECT archived_at FROM categories WHERE id = @i", ("i", id))).Should().Be(firstTime);
    }

    [Fact]
    public async Task Unarchive_returns204_andIsIdempotent()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var id = await InsertCategoryAsync(db, userId, "Market", archived: true);
        await using var factory = Factory(db);
        var client = factory.CreateClient();

        var first = await client.SendAsync(Request(factory, HttpMethod.Post, $"/api/categories/{id}/unarchive", userId));
        var second = await client.SendAsync(Request(factory, HttpMethod.Post, $"/api/categories/{id}/unarchive", userId));

        first.StatusCode.Should().Be(HttpStatusCode.NoContent);
        second.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await db.ScalarAsync<DateTime?>("SELECT archived_at FROM categories WHERE id = @i", ("i", id))).Should().BeNull();
    }

    [Fact]
    public async Task Unarchive_whenActiveCategoryHasTheSameName_returns409NameTaken()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var archivedId = await InsertCategoryAsync(db, userId, "Market", archived: true);
        await InsertCategoryAsync(db, userId, "market");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, $"/api/categories/{archivedId}/unarchive", userId));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await JsonOf(response)).GetProperty("code").GetString().Should().Be("CATEGORY_NAME_TAKEN");
        (await db.ScalarAsync<DateTime?>("SELECT archived_at FROM categories WHERE id = @i", ("i", archivedId))).Should().NotBeNull();
    }

    [Fact]
    public async Task Delete_unusedCategory_returns204()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var id = await InsertCategoryAsync(db, userId, "Market");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Delete, "/api/categories/" + id, userId));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await CountCategoriesAsync(db, userId)).Should().Be(0);
    }

    [Fact]
    public async Task Delete_categoryWithTransactions_returns409InUse_andKeepsTheCategory()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var id = await InsertCategoryAsync(db, userId, "Market");
        await db.ExecuteAsync(
            "INSERT INTO transactions (user_id, category_id, type, amount, occurred_on) VALUES (@u, @c, 'EXPENSE', 10.50, DATE '2026-05-17')",
            ("u", userId), ("c", id));
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Delete, "/api/categories/" + id, userId));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"Category has transactions\",\"status\":409,\"title\":\"Category In Use\",\"code\":\"CATEGORY_IN_USE\"}");
        (await CountCategoriesAsync(db, userId)).Should().Be(1);
    }

    [Fact]
    public async Task OtherUsersCategory_returns404OnEveryEndpoint_andIsNotChanged()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var ownerId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var strangerId = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        var id = await InsertCategoryAsync(db, ownerId, "Market");
        await using var factory = Factory(db);
        var client = factory.CreateClient();
        var url = "/api/categories/" + id;

        var responses = new[]
        {
            await client.SendAsync(Request(factory, HttpMethod.Get, url, strangerId)),
            await client.SendAsync(Request(factory, HttpMethod.Patch, url, strangerId, "{\"name\":\"Hack\"}")),
            await client.SendAsync(Request(factory, HttpMethod.Post, url + "/archive", strangerId)),
            await client.SendAsync(Request(factory, HttpMethod.Post, url + "/unarchive", strangerId)),
            await client.SendAsync(Request(factory, HttpMethod.Delete, url, strangerId)),
        };

        foreach (var response in responses)
        {
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await response.Content.ReadAsStringAsync()).Should().Be(
                "{\"detail\":\"Category not found\",\"status\":404,\"title\":\"Not Found\",\"code\":\"CATEGORY_NOT_FOUND\"}");
        }
        (await db.ScalarAsync<string>("SELECT name FROM categories WHERE id = @i", ("i", id))).Should().Be("Market");
        (await db.ScalarAsync<DateTime?>("SELECT archived_at FROM categories WHERE id = @i", ("i", id))).Should().BeNull();
    }

    [Fact]
    public async Task List_neverShowsAnotherUsersCategories()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var ownerId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var strangerId = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        await InsertCategoryAsync(db, ownerId, "Gizli");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Get, "/api/categories", strangerId));

        (await JsonOf(response)).EnumerateArray().Select(i => i.GetProperty("name").GetString()).Should().NotContain("Gizli");
    }

    [Theory]
    [InlineData("GET", "/api/categories")]
    [InlineData("POST", "/api/categories")]
    [InlineData("GET", "/api/categories/1")]
    [InlineData("PATCH", "/api/categories/1")]
    [InlineData("POST", "/api/categories/1/archive")]
    [InlineData("POST", "/api/categories/1/unarchive")]
    [InlineData("DELETE", "/api/categories/1")]
    public async Task WithoutToken_returns401(string method, string url)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), url));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
