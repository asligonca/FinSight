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
public class TransactionImportApiTests(PostgresTemplateFixture fixture)
{
    private const string BankCsv =
        "İşlem Tarihi;Açıklama;Tutar;Kategori\r\n" +
        "13.05.2026;MİGROS ANKARA;-1.234,56;Market\r\n" +
        "12.05.2026;Maaş Ödemesi;25.000,00;Maaş\r\n" +
        "11.05.2026;İSKİ SU FATURASI;-312,40;Faturalar\r\n" +
        "10.05.2026;Bilinmeyen İşlem;-45,00;\r\n" +
        "09.05.2026;Hatalı Satır;abc;\r\n";

    static TransactionImportApiTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static byte[] Windows1254(string text) => Encoding.GetEncoding(1254).GetBytes(text);

    private static WebApplicationFactory<Program> Factory(TestDatabase db) => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseSetting("JWT_SECRET", "dGVzdC1qd3Qtc2VjcmV0LXRlc3Qtand0LXNlY3JldC0xMjM0NTY3OA==");
        b.UseSetting("DB_URL", db.DatabaseUrl);
        b.UseSetting("DB_USERNAME", db.Username);
        b.UseSetting("DB_PASSWORD", db.Password);
        b.UseSetting("FINSIGHT_SCHEMA_VALIDATE", "true");
    });

    private static HttpRequestMessage Request(WebApplicationFactory<Program> factory, HttpMethod method, string url, long userId, string? json = null, HttpContent? content = null)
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

    private static MultipartFormDataContent FileContent(byte[] bytes, string fileName = "ekstre.csv", string field = "file")
        => new() { { new ByteArrayContent(bytes), field, fileName } };

    private static Task<HttpResponseMessage> PreviewAsync(WebApplicationFactory<Program> factory, long userId, byte[] bytes, string fileName = "ekstre.csv")
        => factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, "/api/transactions/imports/preview", userId, content: FileContent(bytes, fileName)));

    private static Task<HttpResponseMessage> ConfirmAsync(WebApplicationFactory<Program> factory, long userId, string json)
        => factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, "/api/transactions/imports", userId, json));

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private static Task<long> InsertCategoryAsync(TestDatabase db, long userId, string name, string type = "EXPENSE", bool archived = false)
        => db.ScalarAsync<long>(
            "INSERT INTO categories (user_id, name, type, color, icon, archived_at) VALUES (@u, @n, @t, '#F57C00', 'cart', CASE WHEN @a THEN now() ELSE NULL END) RETURNING id",
            ("u", userId), ("n", name), ("t", type), ("a", archived));

    private static Task<long> InsertTransactionAsync(TestDatabase db, long userId, long categoryId, string date, decimal amount, string type = "EXPENSE", string? description = null)
        => db.ScalarAsync<long>(
            "INSERT INTO transactions (user_id, category_id, type, amount, occurred_on, description) VALUES (@u, @c, @t, @a, @d::date, @desc) RETURNING id",
            ("u", userId), ("c", categoryId), ("t", type), ("a", amount), ("d", date), ("desc", (object?)description ?? DBNull.Value));

    private static string Row(int line, string type, string amount, string date, long categoryId, string? description)
        => "{\"line\":" + line + ",\"type\":\"" + type + "\",\"amount\":" + amount + ",\"occurredOn\":\"" + date + "\",\"categoryId\":" + categoryId
           + ",\"description\":" + (description is null ? "null" : "\"" + description + "\"") + "}";

    private static string Body(string fileName, params string[] rows) => "{\"fileName\":\"" + fileName + "\",\"rows\":[" + string.Join(",", rows) + "]}";

    private async Task<(TestDatabase Db, long UserId, long Market, long Bills, long Salary)> SeedAsync()
    {
        var db = await fixture.CreateDatabaseAsync();
        var userId = await UserTestSupport.InsertUserAsync(db, "a@example.com");
        var market = await InsertCategoryAsync(db, userId, "Market");
        var bills = await InsertCategoryAsync(db, userId, "Faturalar");
        var salary = await InsertCategoryAsync(db, userId, "Maaş", "INCOME");
        return (db, userId, market, bills, salary);
    }

    [Fact]
    public async Task Preview_turkishBankCsvInWindows1254_returnsRowsAndSuggestions()
    {
        var (db, userId, market, bills, salary) = await SeedAsync();
        await using var _db = db;
        await InsertTransactionAsync(db, userId, bills, "2026-04-11", 300m, description: "iski su faturası");
        await using var factory = Factory(db);

        var response = await PreviewAsync(factory, userId, Windows1254(BankCsv), "Hesap Hareketleri.csv");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await JsonOf(response);
        body.GetProperty("fileName").GetString().Should().Be("Hesap Hareketleri.csv");
        body.GetProperty("totalRows").GetInt32().Should().Be(5);
        body.GetProperty("validRows").GetInt32().Should().Be(4);
        body.GetProperty("alreadyImportedRows").GetInt32().Should().Be(0);
        var rows = body.GetProperty("rows").EnumerateArray().ToList();

        rows[0].GetProperty("line").GetInt32().Should().Be(2);
        rows[0].GetProperty("occurredOn").GetString().Should().Be("2026-05-13");
        rows[0].GetProperty("amount").GetDecimal().Should().Be(1234.56m);
        rows[0].GetProperty("type").GetString().Should().Be("EXPENSE");
        rows[0].GetProperty("description").GetString().Should().Be("MİGROS ANKARA");
        rows[0].GetProperty("categoryName").GetString().Should().Be("Market");
        rows[0].GetProperty("suggestedCategoryId").GetInt64().Should().Be(market);
        rows[0].GetProperty("errors").GetArrayLength().Should().Be(0);

        rows[1].GetProperty("type").GetString().Should().Be("INCOME");
        rows[1].GetProperty("amount").GetDecimal().Should().Be(25000m);
        rows[1].GetProperty("suggestedCategoryId").GetInt64().Should().Be(salary);

        rows[2].GetProperty("categoryName").GetString().Should().Be("Faturalar");
        rows[2].GetProperty("suggestedCategoryId").GetInt64().Should().Be(bills);
        rows[2].GetProperty("amount").GetDecimal().Should().Be(312.40m);

        rows[3].GetProperty("categoryName").ValueKind.Should().Be(JsonValueKind.Null);
        rows[3].GetProperty("suggestedCategoryId").ValueKind.Should().Be(JsonValueKind.Null);

        rows[4].GetProperty("occurredOn").GetString().Should().Be("2026-05-09");
        rows[4].GetProperty("amount").ValueKind.Should().Be(JsonValueKind.Null);
        rows[4].GetProperty("type").ValueKind.Should().Be(JsonValueKind.Null);
        rows[4].GetProperty("errors").EnumerateArray().Select(e => e.GetString()).Should().Equal("Amount could not be read");
    }

    private static byte[] AxessPdf(params (double X, double Y, string Text)[] texts)
    {
        var builder = new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
        var font = builder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
        var page = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
        foreach (var (x, y, text) in texts)
        {
            page.AddText(text, 8, new UglyToad.PdfPig.Core.PdfPoint(x, y), font);
        }
        return builder.Build();
    }

    [Fact]
    public async Task Preview_axessPdfStatement_returnsSpendingAndRefundsButNotCardPayments()
    {
        var (db, userId, market, _, _) = await SeedAsync();
        await using var _db = db;
        await InsertTransactionAsync(db, userId, market, "2026-04-01", 10m, description: "MIGROS ANKARA");
        await using var factory = Factory(db);
        var pdf = AxessPdf(
            (400, 800, "Axess Hesap Ozetiniz"),
            (42, 760, "Kart Numarasi"), (194, 760, "5209 32** **** 9550"),
            (56, 680, "24/10/2026"), (130, 680, "Akbank Mobil-Odemeniz icin tesekkurler"), (430, 680, "2,646.65(-)"),
            (56, 660, "13/11/2026"), (130, 660, "MIGROS ANKARA"), (430, 660, "1,260.55"),
            (56, 640, "06/11/2026"), (130, 640, "Uyelik Ucreti Iptali"), (430, 640, "918.50(-)"),
            (56, 620, "Genel Toplam"), (430, 620, "342.05"));

        var response = await PreviewAsync(factory, userId, pdf, "23.11.2026 Axess Hesap Özetiniz.pdf");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await JsonOf(response);
        body.GetProperty("fileName").GetString().Should().Be("23.11.2026 Axess Hesap Özetiniz.pdf");
        body.GetProperty("validRows").GetInt32().Should().Be(2);
        body.GetProperty("bank").GetString().Should().Be("Akbank Axess");
        body.GetProperty("cardLastFour").GetString().Should().Be("9550");
        var rows = body.GetProperty("rows").EnumerateArray().ToList();
        rows.Should().HaveCount(2);
        rows[0].GetProperty("occurredOn").GetString().Should().Be("2026-11-13");
        rows[0].GetProperty("amount").GetDecimal().Should().Be(1260.55m);
        rows[0].GetProperty("type").GetString().Should().Be("EXPENSE");
        rows[0].GetProperty("description").GetString().Should().Be("MIGROS ANKARA");
        rows[0].GetProperty("suggestedCategoryId").GetInt64().Should().Be(market);
        rows[1].GetProperty("amount").GetDecimal().Should().Be(918.50m);
        rows[1].GetProperty("type").GetString().Should().Be("INCOME");
    }

    [Fact]
    public async Task Preview_pdfProblems_return400WithFileErrors()
    {
        var (db, userId, _, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        async Task<string> FileErrorAsync(byte[] content)
        {
            var response = await PreviewAsync(factory, userId, content, "ekstre.pdf");
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            return (await JsonOf(response)).GetProperty("errors").GetProperty("file").EnumerateArray().Single().GetString()!;
        }

        var tooLarge = new byte[5 * 1024 * 1024 + 1];
        "%PDF-"u8.CopyTo(tooLarge);
        (await FileErrorAsync(tooLarge)).Should().Be("PDF must be at most 5 MB");
        (await FileErrorAsync("%PDF-1.7 broken"u8.ToArray())).Should().Be("File could not be read as PDF");
        (await FileErrorAsync(AxessPdf())).Should().Be("The PDF has no readable text");
        (await FileErrorAsync([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])).Should().Be("Photos are not supported; upload a PDF, Excel or CSV file");
    }

    [Fact]
    public async Task Preview_suggestsTheCategoryOfTheMostRecentSameDescription()
    {
        var (db, userId, market, bills, _) = await SeedAsync();
        await using var _db = db;
        await InsertTransactionAsync(db, userId, bills, "2026-04-01", 10m, description: "Hepsiburada");
        await InsertTransactionAsync(db, userId, market, "2026-04-20", 10m, description: "HEPSIBURADA");
        await using var factory = Factory(db);

        var response = await PreviewAsync(factory, userId, Encoding.UTF8.GetBytes("Tarih;Açıklama;Tutar\n13.05.2026;hepsiburada;-99,90\n"));

        (await JsonOf(response)).GetProperty("rows")[0].GetProperty("suggestedCategoryId").GetInt64().Should().Be(market);
    }

    [Fact]
    public async Task Preview_doesNotWriteAnything()
    {
        var (db, userId, _, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        (await PreviewAsync(factory, userId, Windows1254(BankCsv))).StatusCode.Should().Be(HttpStatusCode.OK);

        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions")).Should().Be(0);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transaction_imports")).Should().Be(0);
    }

    [Fact]
    public async Task Preview_flagsPossibleDuplicatesOfManualTransactions()
    {
        var (db, userId, market, _, _) = await SeedAsync();
        await using var _db = db;
        await InsertTransactionAsync(db, userId, market, "2026-05-13", 1234.56m);
        await using var factory = Factory(db);

        var response = await PreviewAsync(factory, userId, Windows1254(BankCsv));

        var rows = (await JsonOf(response)).GetProperty("rows").EnumerateArray().ToList();
        rows[0].GetProperty("possibleDuplicate").GetBoolean().Should().BeTrue();
        rows[0].GetProperty("alreadyImported").GetBoolean().Should().BeFalse();
        rows.Skip(1).Should().OnlyContain(r => !r.GetProperty("possibleDuplicate").GetBoolean());
    }

    [Fact]
    public async Task Preview_afterImport_marksRowsAsAlreadyImported()
    {
        var (db, userId, market, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var confirm = await ConfirmAsync(factory, userId, Body("a.csv", Row(2, "EXPENSE", "1234.56", "2026-05-13", market, "MİGROS ANKARA")));
        confirm.StatusCode.Should().Be(HttpStatusCode.Created);

        var response = await PreviewAsync(factory, userId, Windows1254(BankCsv));

        var body = await JsonOf(response);
        body.GetProperty("alreadyImportedRows").GetInt32().Should().Be(1);
        var rows = body.GetProperty("rows").EnumerateArray().ToList();
        rows[0].GetProperty("alreadyImported").GetBoolean().Should().BeTrue();
        rows[0].GetProperty("possibleDuplicate").GetBoolean().Should().BeFalse();
        rows.Skip(1).Should().OnlyContain(r => !r.GetProperty("alreadyImported").GetBoolean());
    }

    [Fact]
    public async Task Preview_fileProblems_return400WithFileErrors()
    {
        var (db, userId, _, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        async Task<string> FileErrorAsync(HttpResponseMessage response)
        {
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            return (await JsonOf(response)).GetProperty("errors").GetProperty("file").EnumerateArray().Single().GetString()!;
        }

        (await FileErrorAsync(await PreviewAsync(factory, userId, []))).Should().Be("File is required");
        (await FileErrorAsync(await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, "/api/transactions/imports/preview", userId,
            content: FileContent([1, 2, 3], field: "other"))))).Should().Be("File is required");
        (await FileErrorAsync(await PreviewAsync(factory, userId, new byte[1024 * 1024 + 1]))).Should().Be("File must be at most 1 MB");
        (await FileErrorAsync(await PreviewAsync(factory, userId, "Tarih;Tutar\n"u8.ToArray()))).Should().Be("File could not be read as CSV");
        (await FileErrorAsync(await PreviewAsync(factory, userId, "Açıklama;Tutar\nx;10\n"u8.ToArray()))).Should().Be("Required columns: date, amount");
        var tooMany = "date;amount\n" + string.Concat(Enumerable.Repeat("2026-01-01;10\n", 1001));
        (await FileErrorAsync(await PreviewAsync(factory, userId, Encoding.UTF8.GetBytes(tooMany)))).Should().Be("File can have at most 1000 rows");
    }

    [Fact]
    public async Task Preview_nonMultipartBody_isRejected()
    {
        var (db, userId, _, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, "/api/transactions/imports/preview", userId, "{}"));

        response.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task Confirm_createsImportedTransactions_listedWithSourceAndCountedInTheSummary()
    {
        var (db, userId, market, bills, salary) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var client = factory.CreateClient();

        var response = await ConfirmAsync(factory, userId, Body("Hesap Hareketleri.csv",
            Row(2, "EXPENSE", "1234.56", "2026-05-13", market, "  MİGROS ANKARA  "),
            Row(3, "INCOME", "25000.00", "2026-05-12", salary, "Maaş Ödemesi"),
            Row(4, "EXPENSE", "\"312.40\"", "2026-05-11", bills, null)));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var result = await JsonOf(response);
        var importId = result.GetProperty("importId").GetInt64();
        result.GetProperty("imported").GetInt32().Should().Be(3);
        result.GetProperty("skippedAlreadyImported").GetInt32().Should().Be(0);

        var list = await client.SendAsync(Request(factory, HttpMethod.Get, "/api/transactions?pageSize=100", userId));
        var items = (await JsonOf(list)).GetProperty("items").EnumerateArray().ToList();
        items.Should().HaveCount(3);
        items.Should().OnlyContain(i => i.GetProperty("source").GetString() == "IMPORT");
        items[0].GetProperty("description").GetString().Should().Be("MİGROS ANKARA");
        items[0].GetProperty("categoryName").GetString().Should().Be("Market");

        var summary = await JsonOf(await client.SendAsync(Request(factory, HttpMethod.Get, "/api/transactions/summary?month=2026-05", userId)));
        summary.GetProperty("income").GetDecimal().Should().Be(25000m);
        summary.GetProperty("expense").GetDecimal().Should().Be(1546.96m);
        summary.GetProperty("transactionCount").GetInt32().Should().Be(3);

        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions WHERE import_id = @i AND source = 'IMPORT' AND import_fingerprint IS NOT NULL", ("i", importId))).Should().Be(3);
        (await db.ScalarAsync<int>("SELECT row_count FROM transaction_imports WHERE id = @i", ("i", importId))).Should().Be(3);
    }

    [Fact]
    public async Task ManualTransactions_haveSourceManual()
    {
        var (db, userId, market, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Post, "/api/transactions", userId,
            "{\"type\":\"EXPENSE\",\"amount\":10,\"occurredOn\":\"2026-05-13\",\"categoryId\":" + market + "}"));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await JsonOf(response)).GetProperty("source").GetString().Should().Be("MANUAL");
    }

    [Fact]
    public async Task Confirm_sameRowsAgain_areAllSkippedWithoutANewImport()
    {
        var (db, userId, market, _, salary) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var body = Body("a.csv", Row(2, "EXPENSE", "50", "2026-05-13", market, "Market"), Row(3, "INCOME", "100", "2026-05-12", salary, "Maaş"));
        (await ConfirmAsync(factory, userId, body)).StatusCode.Should().Be(HttpStatusCode.Created);

        var again = await ConfirmAsync(factory, userId, body);

        again.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await JsonOf(again);
        result.GetProperty("importId").ValueKind.Should().Be(JsonValueKind.Null);
        result.GetProperty("imported").GetInt32().Should().Be(0);
        result.GetProperty("skippedAlreadyImported").GetInt32().Should().Be(2);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions")).Should().Be(2);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transaction_imports")).Should().Be(1);
    }

    [Fact]
    public async Task Confirm_partiallyKnownRows_importsOnlyTheNewOnes()
    {
        var (db, userId, market, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        (await ConfirmAsync(factory, userId, Body("a.csv", Row(2, "EXPENSE", "50", "2026-05-13", market, "Market")))).StatusCode.Should().Be(HttpStatusCode.Created);

        var response = await ConfirmAsync(factory, userId, Body("b.csv", Row(2, "EXPENSE", "50", "2026-05-13", market, "Market"), Row(3, "EXPENSE", "60", "2026-05-14", market, "Market")));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var result = await JsonOf(response);
        result.GetProperty("imported").GetInt32().Should().Be(1);
        result.GetProperty("skippedAlreadyImported").GetInt32().Should().Be(1);
        (await db.ScalarAsync<int>("SELECT row_count FROM transaction_imports WHERE id = @i", ("i", result.GetProperty("importId").GetInt64()))).Should().Be(1);
    }

    [Fact]
    public async Task Confirm_twoIdenticalRowsInOneFile_areBothImported_andStillSkippedOnReimport()
    {
        var (db, userId, market, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var body = Body("a.csv", Row(2, "EXPENSE", "50", "2026-05-13", market, "Kahve"), Row(3, "EXPENSE", "50", "2026-05-13", market, "Kahve"));

        var first = await ConfirmAsync(factory, userId, body);
        var second = await ConfirmAsync(factory, userId, body);

        first.StatusCode.Should().Be(HttpStatusCode.Created);
        (await JsonOf(first)).GetProperty("imported").GetInt32().Should().Be(2);
        (await JsonOf(second)).GetProperty("skippedAlreadyImported").GetInt32().Should().Be(2);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions")).Should().Be(2);
    }

    [Fact]
    public async Task Confirm_concurrentIdenticalRequests_importEachRowOnce()
    {
        var (db, userId, market, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var body = Body("a.csv", Row(2, "EXPENSE", "50", "2026-05-13", market, "Kahve"), Row(3, "EXPENSE", "70", "2026-05-14", market, "Çay"));

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ConfirmAsync(factory, userId, body)));

        responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.Created || r.StatusCode == HttpStatusCode.OK);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions")).Should().Be(2);
        (await db.ScalarAsync<long>("SELECT coalesce(sum(row_count), 0) FROM transaction_imports")).Should().Be(2);
    }

    [Fact]
    public async Task Confirm_invalidRows_return400KeyedByRowIndex_andSaveNothing()
    {
        var (db, userId, market, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await ConfirmAsync(factory, userId, Body("a.csv",
            Row(2, "EXPENSE", "50", "2026-05-13", market, "ok"),
            Row(3, "EXPENSE", "0", "2026-05-13", market, "sıfır"),
            Row(4, "EXPENSE", "10", "1899-01-01", market, "eski"),
            Row(5, "TRANSFER", "10", "2026-05-13", market, "tür")));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await JsonOf(response)).GetProperty("errors");
        errors.GetProperty("rows[1].amount")[0].GetString().Should().Be("Amount must be greater than 0");
        errors.GetProperty("rows[2].occurredOn")[0].GetString().Should().Be("Date must be on or after 1900-01-01");
        errors.GetProperty("rows[3].type")[0].GetString().Should().Be("Type must be INCOME or EXPENSE");
        errors.EnumerateObject().Should().HaveCount(3);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions")).Should().Be(0);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transaction_imports")).Should().Be(0);
    }

    [Fact]
    public async Task Confirm_categoryProblems_areValidationErrorsAndSaveNothing()
    {
        var (db, userId, market, _, salary) = await SeedAsync();
        await using var _db = db;
        var archived = await InsertCategoryAsync(db, userId, "Eski", archived: true);
        var other = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        var othersCategory = await InsertCategoryAsync(db, other, "Başkası");
        await using var factory = Factory(db);

        var response = await ConfirmAsync(factory, userId, Body("a.csv",
            Row(2, "EXPENSE", "50", "2026-05-13", market, "ok"),
            Row(3, "EXPENSE", "50", "2026-05-13", othersCategory, "başkasının"),
            Row(4, "EXPENSE", "50", "2026-05-13", archived, "arşiv"),
            Row(5, "EXPENSE", "50", "2026-05-13", salary, "tür"),
            Row(6, "EXPENSE", "50", "2026-05-13", 999999, "yok")));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await JsonOf(response)).GetProperty("errors");
        errors.GetProperty("rows[1].categoryId")[0].GetString().Should().Be("Category not found");
        errors.GetProperty("rows[2].categoryId")[0].GetString().Should().Be("Category is archived");
        errors.GetProperty("rows[3].categoryId")[0].GetString().Should().Be("Transaction type must match the category type");
        errors.GetProperty("rows[4].categoryId")[0].GetString().Should().Be("Category not found");
        errors.EnumerateObject().Should().HaveCount(4);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions")).Should().Be(0);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transaction_imports")).Should().Be(0);
    }

    [Fact]
    public async Task Confirm_rowCountOutOfRange_returns400()
    {
        var (db, userId, market, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var empty = await ConfirmAsync(factory, userId, Body("a.csv"));
        var tooMany = await ConfirmAsync(factory, userId, Body("a.csv", Enumerable.Repeat(Row(2, "EXPENSE", "5", "2026-05-13", market, "x"), 1001).ToArray()));

        foreach (var response in new[] { empty, tooMany })
        {
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await JsonOf(response)).GetProperty("errors").GetProperty("rows")[0].GetString().Should().Be("Must contain between 1 and 1000 rows");
        }
    }

    [Fact]
    public async Task List_returnsOnlyOwnImportsNewestFirst()
    {
        var (db, userId, market, _, _) = await SeedAsync();
        await using var _db = db;
        var other = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        var otherCategory = await InsertCategoryAsync(db, other, "Market");
        await using var factory = Factory(db);
        await ConfirmAsync(factory, userId, Body("birinci.csv", Row(2, "EXPENSE", "10", "2026-05-13", market, "a")));
        await ConfirmAsync(factory, other, Body("baskasi.csv", Row(2, "EXPENSE", "10", "2026-05-13", otherCategory, "a")));
        await ConfirmAsync(factory, userId, Body("ikinci.csv", Row(2, "EXPENSE", "20", "2026-05-13", market, "b"), Row(3, "EXPENSE", "30", "2026-05-13", market, "c")));

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Get, "/api/transactions/imports", userId));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var items = (await JsonOf(response)).EnumerateArray().ToList();
        items.Select(i => i.GetProperty("fileName").GetString()).Should().Equal("ikinci.csv", "birinci.csv");
        items.Select(i => i.GetProperty("rowCount").GetInt32()).Should().Equal(2, 1);
        items[0].TryGetProperty("createdAt", out _).Should().BeTrue();
        items[0].TryGetProperty("id", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Delete_undoesExactlyThatImport()
    {
        var (db, userId, market, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var manual = await InsertTransactionAsync(db, userId, market, "2026-05-13", 5m);
        var first = await JsonOf(await ConfirmAsync(factory, userId, Body("a.csv", Row(2, "EXPENSE", "10", "2026-05-13", market, "a"), Row(3, "EXPENSE", "11", "2026-05-13", market, "b"))));
        var second = await JsonOf(await ConfirmAsync(factory, userId, Body("b.csv", Row(2, "EXPENSE", "12", "2026-05-13", market, "c"))));

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Delete, "/api/transactions/imports/" + first.GetProperty("importId").GetInt64(), userId));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await db.StringsAsync("SELECT amount::text AS a FROM transactions ORDER BY amount")).Should().Equal("5.00", "12.00");
        (await db.ScalarAsync<long>("SELECT count(*) FROM transaction_imports")).Should().Be(1);
        (await db.ScalarAsync<long>("SELECT id FROM transaction_imports")).Should().Be(second.GetProperty("importId").GetInt64());
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions WHERE id = @i", ("i", manual))).Should().Be(1);

        var again = await ConfirmAsync(factory, userId, Body("a.csv", Row(2, "EXPENSE", "10", "2026-05-13", market, "a")));
        again.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Delete_otherUsersOrMissingImport_returns404ImportNotFound()
    {
        var (db, userId, market, _, _) = await SeedAsync();
        await using var _db = db;
        var other = await UserTestSupport.InsertUserAsync(db, "b@example.com");
        await using var factory = Factory(db);
        var created = await JsonOf(await ConfirmAsync(factory, userId, Body("a.csv", Row(2, "EXPENSE", "10", "2026-05-13", market, "a"))));
        var id = created.GetProperty("importId").GetInt64();

        var foreign = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Delete, "/api/transactions/imports/" + id, other));
        var missing = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Delete, "/api/transactions/imports/999999", userId));

        foreach (var response in new[] { foreign, missing })
        {
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            var body = await JsonOf(response);
            body.GetProperty("code").GetString().Should().Be("IMPORT_NOT_FOUND");
            body.GetProperty("detail").GetString().Should().Be("Import not found");
        }
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions")).Should().Be(1);
    }

    [Fact]
    public async Task DeletingTheUser_cascadesImportsAndTheirTransactions()
    {
        var (db, userId, market, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        await ConfirmAsync(factory, userId, Body("a.csv", Row(2, "EXPENSE", "10", "2026-05-13", market, "a")));

        await db.ExecuteAsync("DELETE FROM users WHERE id = @id", ("id", userId));

        (await db.ScalarAsync<long>("SELECT count(*) FROM transaction_imports")).Should().Be(0);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions")).Should().Be(0);
    }

    [Fact]
    public async Task Imports_doNotClashWithTransactionIdRoute()
    {
        var (db, userId, market, _, _) = await SeedAsync();
        await using var _db = db;
        await using var factory = Factory(db);
        var id = await InsertTransactionAsync(db, userId, market, "2026-05-13", 5m);

        var transaction = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Get, "/api/transactions/" + id, userId));
        var imports = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Get, "/api/transactions/imports", userId));

        transaction.StatusCode.Should().Be(HttpStatusCode.OK);
        (await JsonOf(transaction)).GetProperty("source").GetString().Should().Be("MANUAL");
        imports.StatusCode.Should().Be(HttpStatusCode.OK);
        (await JsonOf(imports)).GetArrayLength().Should().Be(0);
    }

    [Theory]
    [InlineData("POST", "/api/transactions/imports/preview")]
    [InlineData("POST", "/api/transactions/imports")]
    [InlineData("GET", "/api/transactions/imports")]
    [InlineData("DELETE", "/api/transactions/imports/1")]
    public async Task WithoutToken_returns401(string method, string url)
    {
        var db = await fixture.CreateDatabaseAsync();
        await using var _db = db;
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), url));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
