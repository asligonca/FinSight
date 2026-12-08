using System.Globalization;
using System.Net;
using FinSight.IntegrationTests.Support;
using Microsoft.IdentityModel.JsonWebTokens;

namespace FinSight.IntegrationTests.Auth;

// Adım 7 uçtan uca: gerçek Program + gerçek PostgreSQL + gerçek servisler + gerçek JWT hattı (mail ve Google mock'lu, saat FakeTimeProvider).
// Her test kendi veritabanında (şablondan kopya) çalışır. Set-Cookie başlığı harfi harfine doğrulanır.
[Collection(DatabaseCollection.Name)]
public class AuthApiEndToEndTests(PostgresTemplateFixture fixture)
{
    private static string HttpDate(DateTimeOffset value)
        => value.UtcDateTime.ToString("ddd, dd MMM yyyy HH':'mm':'ss 'GMT'", CultureInfo.InvariantCulture);

    // Spring ResponseCookie biçimi: `name=v; Path=/api/auth; Max-Age=N; Expires=<RFC1123>; Secure; HttpOnly; SameSite=Strict`
    private static string ExpectedCookie(string raw, DateTimeOffset now, TimeSpan ttl)
        => $"refresh_token={raw}; Path=/api/auth; Max-Age={(long)ttl.TotalSeconds}; Expires={HttpDate(now + ttl)}; Secure; HttpOnly; SameSite=Strict";

    private const string ClearedCookie =
        "refresh_token=; Path=/api/auth; Max-Age=0; Expires=Thu, 01 Jan 1970 00:00:00 GMT; Secure; HttpOnly; SameSite=Strict";

    private static async Task<string> ProvidersJsonAsync(AuthApp app, string access)
        => await (await app.GetAsync("/api/auth/providers", access)).Content.ReadAsStringAsync();

    private static bool EmailVerifiedClaim(string accessToken) => new JsonWebToken(accessToken).GetPayloadValue<bool>("email_verified");

    // ---------- register -> mail -> verify-email -> login -> /users/me -> refresh (rotation + reuse) ----------

    [Fact]
    public async Task Register_verifyEmail_login_me_refresh_reuseRevokesFamily()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);

        // register: 201 + {email} (id yok, sızıntı kapalı); email normalize edilir; hesap doğrulanmamış; cookie YOK
        var register = await app.PostAsync("/api/auth/register",
            new { firstName = "Ali", lastName = "Veli", email = "  Ali.Veli@Example.COM ".Trim(), password = AuthApp.Password });
        register.StatusCode.Should().Be(HttpStatusCode.Created);
        register.Content.Headers.NonValidated["Content-Type"].ToString().Should().Be("application/json");
        register.Headers.Contains("Set-Cookie").Should().BeFalse();
        var json = await AuthApp.JsonAsync(register);
        json.TryGetProperty("id", out _).Should().BeFalse();
        json.GetProperty("email").GetString().Should().Be("ali.veli@example.com");
        var id = await db.ScalarAsync<long>("SELECT id FROM users WHERE email = @e", ("e", "ali.veli@example.com"));
        (await db.ScalarAsync<bool>("SELECT email_verified FROM users WHERE id = @id", ("id", id))).Should().BeFalse();

        // mail (commit sonrası): doğrulama linki, token DB'de yalnız hash olarak
        var mail = app.Mails.To("ali.veli@example.com").Should().ContainSingle().Which;
        mail.Subject.Should().Be("FinSight: E-posta adresini doğrula");
        var token = app.Mails.LastTokenFor("ali.veli@example.com");
        (await db.ScalarAsync<string>("SELECT token_hash FROM email_verification_tokens WHERE user_id = @id", ("id", id))).Should().NotBe(token);

        // GET sayfa: forma token taşınır, hiçbir şey değişmez (mail tarayıcıları linki önceden açar)
        var page = await app.GetAsync($"/api/auth/verify-email?token={token}");
        page.StatusCode.Should().Be(HttpStatusCode.OK);
        page.Content.Headers.NonValidated["Content-Type"].ToString().Should().Be("text/html;charset=UTF-8");
        page.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
        page.Headers.GetValues("Cache-Control").Should().Equal("no-store");
        (await page.Content.ReadAsStringAsync()).Should().Contain($"value=\"{token}\"").And.Contain("method=\"post\"");
        (await db.ScalarAsync<bool>("SELECT email_verified FROM users WHERE id = @id", ("id", id))).Should().BeFalse();
        (await db.ScalarAsync<DateTimeOffset?>("SELECT used_at FROM email_verification_tokens WHERE user_id = @id", ("id", id))).Should().BeNull();

        // doğrulanmamış kullanıcı da giriş yapar; claim false
        var early = await app.LoginAsync("ali.veli@example.com");
        EmailVerifiedClaim(early.AccessToken).Should().BeFalse();

        // POST doğrulama: 200 başarı sayfası; aynı token ikinci kez kullanılamaz (400 genel mesaj)
        var verify = await app.VerifyPostAsync(token);
        verify.StatusCode.Should().Be(HttpStatusCode.OK);
        (await verify.Content.ReadAsStringAsync()).Should().Contain("Email adresiniz doğrulandı");
        verify.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
        (await db.ScalarAsync<bool>("SELECT email_verified FROM users WHERE id = @id", ("id", id))).Should().BeTrue();
        var again = await app.VerifyPostAsync(token);
        again.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await again.Content.ReadAsStringAsync()).Should().Contain("geçersiz ya da süresi dolmuş");

        // login: gövde + cookie (harfi harfine), refresh token gövdede yok
        var loginResponse = await app.PostAsync("/api/auth/login", new { email = "ALI.VELI@example.com", password = AuthApp.Password });
        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var login = await LoginResult.FromAsync(loginResponse);
        login.ExpiresIn.Should().Be(300);
        (await AuthApp.JsonAsync(loginResponse)).TryGetProperty("refreshToken", out _).Should().BeFalse();
        (await loginResponse.Content.ReadAsStringAsync()).Should().Be(
            $"{{\"accessToken\":\"{login.AccessToken}\",\"tokenType\":\"Bearer\",\"expiresIn\":300}}");
        login.SetCookie.Should().Be(ExpectedCookie(login.RefreshToken, app.Clock.GetUtcNow(), TimeSpan.FromDays(14)));
        EmailVerifiedClaim(login.AccessToken).Should().BeTrue();

        // /users/me: kimlik token'ın sub'ından
        var me = await app.MeAsync(login.AccessToken);
        me.GetProperty("id").GetInt64().Should().Be(id);
        me.GetProperty("email").GetString().Should().Be("ali.veli@example.com");
        me.GetProperty("emailVerified").GetBoolean().Should().BeTrue();

        // refresh: rotation, yeni cookie harfi harfine, yeni access token
        app.Clock.Advance(TimeSpan.FromSeconds(20));
        var refreshResponse = await app.RefreshAsync(login.RefreshToken);
        refreshResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var rotated = await LoginResult.FromAsync(refreshResponse);
        rotated.RefreshToken.Should().NotBe(login.RefreshToken);
        rotated.AccessToken.Should().NotBe(login.AccessToken);
        rotated.SetCookie.Should().Be(ExpectedCookie(rotated.RefreshToken, app.Clock.GetUtcNow(), TimeSpan.FromDays(14)));
        (await app.GetAsync("/api/users/me", rotated.AccessToken)).StatusCode.Should().Be(HttpStatusCode.OK);

        // ESKİ cookie tekrar kullanılırsa: 401 + cookie temizlenir + AİLE iptal (yenisi de ölür)
        var reuse = await app.RefreshAsync(login.RefreshToken);
        reuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await reuse.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"Refresh token is missing, invalid or expired\",\"status\":401,\"title\":\"Unauthorized\","
            + "\"code\":\"REFRESH_TOKEN_INVALID\"}");
        reuse.Headers.GetValues("Set-Cookie").Should().ContainSingle().Which.Should().Be(ClearedCookie);
        (await app.RefreshAsync(rotated.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await db.ScalarAsync<long>(
            "SELECT count(*) FROM refresh_tokens rt WHERE rt.family_id = (SELECT family_id FROM refresh_tokens ORDER BY id DESC LIMIT 1) AND rt.revoked_at IS NULL"))
            .Should().Be(0);
        // başka oturum ailesi (erken giriş) etkilenmez
        (await app.RefreshAsync(early.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refresh_requiresCsrfHeader_andUnknownOrMissingCookieGives401WithClearedCookie()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (_, email) = await app.RegisterVerifiedAsync();
        var login = await app.LoginAsync(email);

        // X-Requested-With yok: cookie geçerli olsa bile 403, token TÜKETİLMEZ
        var noHeader = await app.PostAsync("/api/auth/refresh", cookie: $"refresh_token={login.RefreshToken}");
        noHeader.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await AuthApp.JsonAsync(noHeader)).GetProperty("detail").GetString().Should().Be("You do not have permission to access this resource");
        var blankHeader = await app.PostAsync("/api/auth/refresh", cookie: $"refresh_token={login.RefreshToken}", requestedWith: "  ");
        blankHeader.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // cookie yok / bilinmeyen / boş
        foreach (var cookie in new string?[] { null, "refresh_token=bilinmeyen-token", "refresh_token=", "baska=1" })
        {
            var response = await app.PostAsync("/api/auth/refresh", cookie: cookie, requestedWith: "FinSight");
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, cookie);
            response.Headers.GetValues("Set-Cookie").Should().ContainSingle().Which.Should().Be(ClearedCookie);
            (await AuthApp.JsonAsync(response)).GetProperty("code").GetString().Should().Be("REFRESH_TOKEN_INVALID");
        }

        // başlıksız denemeler token'ı yakmadı: gerçek cookie hâlâ çalışır
        (await app.RefreshAsync(login.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refresh_worksAfterAccessTokenExpiry_butNotAfterRefreshTokenExpiry()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (_, email) = await app.RegisterVerifiedAsync();
        var login = await app.LoginAsync(email);

        // access token 5 dk: süre dolunca Bearer 401, ama refresh (Bearer'sız) yeni access token verir
        app.Clock.Advance(TimeSpan.FromMinutes(7));
        (await app.GetAsync("/api/users/me", login.AccessToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var refreshed = await LoginResult.FromAsync(await app.RefreshAsync(login.RefreshToken));
        (await app.GetAsync("/api/users/me", refreshed.AccessToken)).StatusCode.Should().Be(HttpStatusCode.OK);

        // refresh token 14 gün: dolunca 401
        app.Clock.Advance(TimeSpan.FromDays(15));
        (await app.RefreshAsync(refreshed.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---------- logout / logout-all / change-password ----------

    [Fact]
    public async Task Logout_endsOnlyThisSession_isIdempotent_andNeedsCsrfHeader()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (_, email) = await app.RegisterVerifiedAsync();
        var a = await app.LoginAsync(email);
        var b = await app.LoginAsync(email);

        (await app.PostAsync("/api/auth/logout", cookie: $"refresh_token={a.RefreshToken}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var logout = await app.LogoutAsync(a.RefreshToken);
        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await logout.Content.ReadAsStringAsync()).Should().BeEmpty();
        logout.Headers.GetValues("Set-Cookie").Should().ContainSingle().Which.Should().Be(ClearedCookie);

        (await app.RefreshAsync(a.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await app.RefreshAsync(b.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.OK);

        // cookie yoksa / bilinmiyorsa da 204 + temizleme (Bearer gerekmez)
        foreach (var token in new string?[] { null, "bilinmeyen", a.RefreshToken })
        {
            var response = await app.LogoutAsync(token);
            response.StatusCode.Should().Be(HttpStatusCode.NoContent);
            response.Headers.GetValues("Set-Cookie").Should().ContainSingle().Which.Should().Be(ClearedCookie);
        }
    }

    [Fact]
    public async Task LogoutAll_revokesEverySession_andNeedsBearer()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (_, email) = await app.RegisterVerifiedAsync();
        var a = await app.LoginAsync(email);
        var b = await app.LoginAsync(email);

        (await app.PostAsync("/api/auth/logout-all")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await app.RefreshAsync(a.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.OK);   // 401 sonrası hiçbir şey iptal olmadı

        var response = await app.PostAsync("/api/auth/logout-all", bearer: b.AccessToken);
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.Headers.GetValues("Set-Cookie").Should().ContainSingle().Which.Should().Be(ClearedCookie);
        (await app.RefreshAsync(a.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await app.RefreshAsync(b.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ChangePassword_wrongCurrentIs400_thenRevokesAllSessionsAndSwitchesPassword()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (_, email) = await app.RegisterVerifiedAsync();
        var a = await app.LoginAsync(email);
        var b = await app.LoginAsync(email);

        var wrong = await app.PostAsync("/api/auth/change-password",
            new { currentPassword = "yanlis-sifre-123456", newPassword = AuthApp.NewPassword }, bearer: a.AccessToken);
        wrong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        wrong.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await wrong.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"Current password is incorrect\",\"status\":400,\"title\":\"Invalid Current Password\","
            + "\"code\":\"INVALID_CURRENT_PASSWORD\"}");
        (await app.RefreshAsync(b.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.OK);   // yanlış denemede oturumlar durur

        var ok = await app.PostAsync("/api/auth/change-password",
            new { currentPassword = AuthApp.Password, newPassword = AuthApp.NewPassword }, bearer: a.AccessToken);
        ok.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // TÜM oturumlar kapandı; eski şifre geçmez; yenisi geçer; eldeki access token süresi dolana dek çalışır (stateless)
        (await app.RefreshAsync(a.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await app.RefreshAsync(b.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await app.PostAsync("/api/auth/login", new { email, password = AuthApp.Password })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await app.PostAsync("/api/auth/login", new { email, password = AuthApp.NewPassword })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await app.GetAsync("/api/users/me", a.AccessToken)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ---------- delete-account -> login 403 -> restore ----------

    [Fact]
    public async Task DeleteAccount_blocksLoginWith403_thenRestoreBringsItBack()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (id, email) = await app.RegisterVerifiedAsync();
        var session = await app.LoginAsync(email);

        // şifre yanlışsa 400, hesap dokunulmaz
        var wrong = await app.PostAsync("/api/auth/delete-account", new { currentPassword = "yanlis-sifre-123456" }, bearer: session.AccessToken);
        wrong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await db.ScalarAsync<DateTimeOffset?>("SELECT deleted_at FROM users WHERE id = @id", ("id", id))).Should().BeNull();

        var requestedAt = app.Clock.GetUtcNow();
        var delete = await app.PostAsync("/api/auth/delete-account", new { currentPassword = AuthApp.Password }, bearer: session.AccessToken);
        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await db.ScalarAsync<DateTimeOffset?>("SELECT deleted_at FROM users WHERE id = @id", ("id", id))).Should().NotBeNull();

        // oturumlar kapandı; login 403 ACCOUNT_PENDING_DELETION + purgeAt (talep + 30 gün)
        (await app.RefreshAsync(session.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var login = await app.PostAsync("/api/auth/login", new { email, password = AuthApp.Password });
        login.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = await AuthApp.JsonAsync(login);
        body.GetProperty("code").GetString().Should().Be("ACCOUNT_PENDING_DELETION");
        body.GetProperty("title").GetString().Should().Be("Account Pending Deletion");
        body.GetProperty("purgeAt").GetString().Should().Be(requestedAt.AddDays(30).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
        login.Headers.Contains("Set-Cookie").Should().BeFalse();
        // yanlış şifreyle silinme bekleyen hesabın varlığı sızmaz
        (await app.PostAsync("/api/auth/login", new { email, password = "yanlis-sifre-123456" })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // restore: Bearer'sız, email + şifre. Yanlış şifre 401
        (await app.PostAsync("/api/auth/restore", new { email, password = "yanlis-sifre-123456" })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var restore = await app.PostAsync("/api/auth/restore", new { email, password = AuthApp.Password });
        restore.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await db.ScalarAsync<DateTimeOffset?>("SELECT deleted_at FROM users WHERE id = @id", ("id", id))).Should().BeNull();
        (await app.PostAsync("/api/auth/login", new { email, password = AuthApp.Password })).StatusCode.Should().Be(HttpStatusCode.OK);

        // silinmesi beklemeyen hesapta restore zararsız (204)
        (await app.PostAsync("/api/auth/restore", new { email, password = AuthApp.Password })).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task DeleteAccount_afterGracePeriod_loginAndRestoreLookLikeWrongPassword()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (_, email) = await app.RegisterVerifiedAsync();
        var session = await app.LoginAsync(email);
        (await app.PostAsync("/api/auth/delete-account", new { currentPassword = AuthApp.Password }, bearer: session.AccessToken))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        app.Clock.Advance(TimeSpan.FromDays(31));

        // purge job'u henüz çalışmasa da hesap fiilen yok: yanlış şifreyle aynı cevap
        var login = await app.PostAsync("/api/auth/login", new { email, password = AuthApp.Password });
        login.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await AuthApp.JsonAsync(login)).GetProperty("detail").GetString().Should().Be("Invalid email or password");
        (await app.PostAsync("/api/auth/restore", new { email, password = AuthApp.Password })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---------- change-email ----------

    [Fact]
    public async Task ChangeEmail_fullFlow_pendingUntilNewAddressIsVerified()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (id, oldEmail) = await app.RegisterVerifiedAsync(app.NextEmail("old"));
        var newEmail = app.NextEmail("new");
        var session = await app.LoginAsync(oldEmail);

        var change = await app.PostAsync("/api/auth/change-email",
            new { currentPassword = AuthApp.Password, newEmail = newEmail.ToUpperInvariant() }, bearer: session.AccessToken);
        change.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // mail yeni adrese gider; eski adrese uyarı gider
        var toNew = app.Mails.To(newEmail).Should().ContainSingle().Which;
        toNew.Subject.Should().Be("FinSight: Yeni e-posta adresini doğrula");
        var notice = app.Mails.To(oldEmail).Last();
        notice.Subject.Should().Be("FinSight: E-posta adresin değiştirilmek isteniyor");

        // giriş adresi HEMEN değişmez: pendingEmail görünür
        var me = await app.MeAsync(session.AccessToken);
        me.GetProperty("email").GetString().Should().Be(oldEmail);
        me.GetProperty("pendingEmail").GetString().Should().Be(newEmail);

        // hemen tekrar: bekleme süresi dolmadı -> 429 + Retry-After (60 sn), bekleyen adres değişmedi
        var again = await app.PostAsync("/api/auth/change-email",
            new { currentPassword = AuthApp.Password, newEmail = app.NextEmail("other") }, bearer: session.AccessToken);
        again.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        again.Headers.GetValues("Retry-After").Should().Equal("60");
        (await app.MeAsync(session.AccessToken)).GetProperty("pendingEmail").GetString().Should().Be(newEmail);

        // resend-verification de aynı bekleme: kalan süre saniye cinsinden düşer
        app.Clock.Advance(TimeSpan.FromSeconds(20));
        var resend429 = await app.PostAsync("/api/auth/resend-verification", bearer: session.AccessToken);
        resend429.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        resend429.Headers.GetValues("Retry-After").Should().Equal("40");
        (await resend429.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"Verification email was requested too recently, please try again later\",\"status\":429,\"title\":\"Too Many Requests\"}");

        // bekleme bitince resend: mail yine BEKLEYEN yeni adrese gider, eski token geçersizleşir
        var firstToken = app.Mails.LastTokenFor(newEmail);
        app.Clock.Advance(TimeSpan.FromSeconds(41));
        var resend = await app.PostAsync("/api/auth/resend-verification", bearer: session.AccessToken);
        resend.StatusCode.Should().Be(HttpStatusCode.OK);
        (await resend.Content.ReadAsStringAsync()).Should().Be("{\"result\":\"SENT\"}");
        var secondToken = app.Mails.LastTokenFor(newEmail);
        secondToken.Should().NotBe(firstToken);
        (await app.VerifyPostAsync(firstToken)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // link: adres geçişi olur
        var verify = await app.VerifyPostAsync(secondToken);
        verify.StatusCode.Should().Be(HttpStatusCode.OK);
        var after = await app.MeAsync(session.AccessToken);
        after.GetProperty("email").GetString().Should().Be(newEmail);
        after.GetProperty("pendingEmail").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        (await app.PostAsync("/api/auth/login", new { email = oldEmail, password = AuthApp.Password })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await app.PostAsync("/api/auth/login", new { email = newEmail, password = AuthApp.Password })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await app.VerifyPostAsync(secondToken)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await db.ScalarAsync<long>("SELECT count(*) FROM users WHERE id = @id AND email = @e", ("id", id), ("e", newEmail))).Should().Be(1);
    }

    // ---------- hata kodları ----------

    [Fact]
    public async Task Register_duplicateEmail_returns201WithTheSameBody_createsNoUserAndSendsNoMail_caseInsensitively()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var first = await app.PostAsync("/api/auth/register",
            new { firstName = "Ayşe", email = "ayse@example.com", password = AuthApp.Password });
        var firstBody = await first.Content.ReadAsStringAsync();
        app.Mails.To("ayse@example.com").Should().HaveCount(1);

        var response = await app.PostAsync("/api/auth/register",
            new { firstName = "Mallory", email = "AYSE@Example.com", password = "baska-bir-uzun-sifre-456" });

        first.StatusCode.Should().Be(HttpStatusCode.Created);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await response.Content.ReadAsStringAsync()).Should().Be(firstBody).And.Be("{\"email\":\"ayse@example.com\"}");
        (await db.ScalarAsync<long>("SELECT count(*) FROM users")).Should().Be(1);
        (await db.ScalarAsync<long>("SELECT count(*) FROM user_identities")).Should().Be(1);
        (await db.ScalarAsync<long>("SELECT count(*) FROM email_verification_tokens")).Should().Be(1);
        app.Mails.Sent.Should().HaveCount(1);   // yinelenen kayıt için ikinci mail gitmedi
        // Mevcut hesap değişmedi: eski parola geçerli, yinelenen isteğin parolası geçersiz
        (await app.PostAsync("/api/auth/login", new { email = "ayse@example.com", password = AuthApp.Password })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await app.PostAsync("/api/auth/login", new { email = "ayse@example.com", password = "baska-bir-uzun-sifre-456" })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Register_concurrentSameEmail_bothReturn201AndOnlyOneUserIsCreated()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        using var gate = new Barrier(2);

        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
        {
            gate.SignalAndWait(TimeSpan.FromSeconds(10));
            return await app.PostAsync("/api/auth/register",
                new { firstName = "Ayşe", email = "yaris@example.com", password = AuthApp.Password });
        })));

        responses.Should().AllSatisfy(r => r.StatusCode.Should().Be(HttpStatusCode.Created));
        foreach (var r in responses)
        {
            (await r.Content.ReadAsStringAsync()).Should().Be("{\"email\":\"yaris@example.com\"}");
        }
        (await db.ScalarAsync<long>("SELECT count(*) FROM users")).Should().Be(1);
        app.Mails.To("yaris@example.com").Should().HaveCount(1);
    }

    [Fact]
    public async Task PatchMe_phoneOfAnotherUser_returns409PhoneAlreadyExists()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (_, first) = await app.RegisterVerifiedAsync();
        var (_, second) = await app.RegisterVerifiedAsync();
        var a = await app.LoginAsync(first);
        var b = await app.LoginAsync(second);

        (await app.PatchAsync("/api/users/me", "{\"phone\":\"+905551234567\"}", a.AccessToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        var conflict = await app.PatchAsync("/api/users/me", "{\"phone\":\"+905551234567\"}", b.AccessToken);

        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await conflict.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"Phone already exists\",\"status\":409,\"title\":\"Phone Conflict\","
            + "\"code\":\"PHONE_ALREADY_EXISTS\"}");
    }

    [Fact]
    public async Task SensitiveActions_unverifiedAccountCannotChangeEmail_403EmailNotVerified()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (_, email) = await app.RegisterAsync();
        var session = await app.LoginAsync(email);

        var response = await app.PostAsync("/api/auth/change-email",
            new { currentPassword = AuthApp.Password, newEmail = app.NextEmail() }, bearer: session.AccessToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"Email address must be verified to perform this action\",\"status\":403,\"title\":\"Email Not Verified\",\"code\":\"EMAIL_NOT_VERIFIED\"}");
    }

    [Fact]
    public async Task ChangeEmail_toAnExistingAddress_returns409()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (_, email) = await app.RegisterVerifiedAsync();
        var (_, taken) = await app.RegisterAsync();
        var session = await app.LoginAsync(email);

        var response = await app.PostAsync("/api/auth/change-email",
            new { currentPassword = AuthApp.Password, newEmail = taken }, bearer: session.AccessToken);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await AuthApp.JsonAsync(response)).GetProperty("code").GetString().Should().Be("EMAIL_ALREADY_EXISTS");
    }

    [Fact]
    public async Task ResendVerification_unverified_sendsAgainAfterCooldown_and429Before()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (_, email) = await app.RegisterAsync();
        var session = await app.LoginAsync(email);

        var tooSoon = await app.PostAsync("/api/auth/resend-verification", bearer: session.AccessToken);
        tooSoon.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        tooSoon.Headers.GetValues("Retry-After").Should().Equal("60");
        app.Mails.To(email).Should().ContainSingle();

        app.Clock.Advance(TimeSpan.FromSeconds(61));
        var ok = await app.PostAsync("/api/auth/resend-verification", bearer: session.AccessToken);
        ok.StatusCode.Should().Be(HttpStatusCode.OK);
        app.Mails.To(email).Should().HaveCount(2);

        // doğrulanınca resend ALREADY_VERIFIED döner, mail gitmez
        (await app.VerifyPostAsync(app.Mails.LastTokenFor(email))).StatusCode.Should().Be(HttpStatusCode.OK);
        var already = await app.PostAsync("/api/auth/resend-verification", bearer: session.AccessToken);
        already.StatusCode.Should().Be(HttpStatusCode.OK);
        (await already.Content.ReadAsStringAsync()).Should().Be("{\"result\":\"ALREADY_VERIFIED\"}");
        app.Mails.To(email).Should().HaveCount(2);
    }

    [Fact]
    public async Task ResendVerification_forAUserDeletedMeanwhile_returns404()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (id, email) = await app.RegisterAsync();
        var session = await app.LoginAsync(email);
        await db.ExecuteAsync("DELETE FROM users WHERE id = @id", ("id", id));

        var response = await app.PostAsync("/api/auth/resend-verification", bearer: session.AccessToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Login_badCredentials_areIndistinguishable_andInvalidBodiesGetFieldErrors()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (_, email) = await app.RegisterVerifiedAsync();

        var wrongPassword = await app.PostAsync("/api/auth/login", new { email, password = "yanlis-sifre-123456" });
        var unknownUser = await app.PostAsync("/api/auth/login", new { email = "yok@example.com", password = AuthApp.Password });
        wrongPassword.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        unknownUser.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await wrongPassword.Content.ReadAsStringAsync()).Should().Be(await unknownUser.Content.ReadAsStringAsync());
        wrongPassword.Headers.Contains("Set-Cookie").Should().BeFalse();

        var invalid = await app.PostAsync("/api/auth/register", new { firstName = "", email = "bozuk", password = "kisa" });
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await AuthApp.JsonAsync(invalid)).GetProperty("errors");
        errors.GetProperty("firstName")[0].GetString().Should().Be("First name is required");
        errors.GetProperty("email")[0].GetString().Should().Be("Email format is invalid");
        errors.GetProperty("password")[0].GetString().Should().Be("Password must be between 15 and 72 characters");
    }

    [Fact]
    public async Task ProtectedEndpoints_withoutBearer_return401_andPublicOnesWorkWithout()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);

        foreach (var path in new[] { "/api/auth/logout-all", "/api/auth/change-password", "/api/auth/change-email", "/api/auth/delete-account", "/api/auth/resend-verification" })
        {
            var response = await app.PostAsync(path, new { currentPassword = AuthApp.Password, newPassword = AuthApp.NewPassword, newEmail = "a@b.co" });
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, path);
            response.Headers.WwwAuthenticate.ToString().Should().Be("Bearer", path);
        }
        (await app.GetAsync("/api/auth/providers")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await app.GetAsync("/api/auth/verify-email?token=x")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ---------- providers ----------

    [Fact]
    public async Task Providers_listsLinkedLoginMethods()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (_, email) = await app.RegisterVerifiedAsync();
        var session = await app.LoginAsync(email);

        var response = await app.GetAsync("/api/auth/providers", session.AccessToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("{\"providers\":[\"LOCAL\"]}");
    }

    // ---------- Google ----------

    [Fact]
    public async Task Google_newUser_isCreatedVerified_withCookie_andSameSubReturnsSameUser()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);

        var first = await app.PostAsync("/api/auth/google", new { idToken = app.GoogleToken("g-sub-1", "yeni.kullanici@example.com") });
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        var login = await LoginResult.FromAsync(first);
        login.SetCookie.Should().Be(ExpectedCookie(login.RefreshToken, app.Clock.GetUtcNow(), TimeSpan.FromDays(14)));
        EmailVerifiedClaim(login.AccessToken).Should().BeTrue();

        var me = await app.MeAsync(login.AccessToken);
        me.GetProperty("email").GetString().Should().Be("yeni.kullanici@example.com");
        me.GetProperty("firstName").GetString().Should().Be("Ayşe");
        me.GetProperty("lastName").GetString().Should().Be("Yılmaz");
        me.GetProperty("emailVerified").GetBoolean().Should().BeTrue();
        (await ProvidersJsonAsync(app, login.AccessToken)).Should().Be("{\"providers\":[\"GOOGLE\"]}");

        // aynı sub tekrar: aynı kullanıcı (email değişse bile sub'a bakılır)
        var second = await app.GoogleLoginAsync(app.GoogleToken("g-sub-1", "baska@example.com"));
        (await app.MeAsync(second.AccessToken)).GetProperty("id").GetInt64().Should().Be(me.GetProperty("id").GetInt64());
        (await db.ScalarAsync<long>("SELECT count(*) FROM users")).Should().Be(1);
    }

    [Fact]
    public async Task Google_linksToVerifiedLocalAccount_andPasswordLoginStillWorks()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (id, email) = await app.RegisterVerifiedAsync();

        var login = await app.GoogleLoginAsync(app.GoogleToken("g-sub-2", email));

        (await app.MeAsync(login.AccessToken)).GetProperty("id").GetInt64().Should().Be(id);
        (await ProvidersJsonAsync(app, login.AccessToken)).Should().Be("{\"providers\":[\"LOCAL\",\"GOOGLE\"]}");
        (await app.PostAsync("/api/auth/login", new { email, password = AuthApp.Password })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Google_takesOverUnverifiedLocalRegistration_removingPasswordAndSessions()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (id, email) = await app.RegisterAsync();   // saldırganın önceden kaydı: doğrulanmadı
        var attackerSession = await app.LoginAsync(email);

        var login = await app.GoogleLoginAsync(app.GoogleToken("g-sub-3", email));

        (await app.MeAsync(login.AccessToken)).GetProperty("id").GetInt64().Should().Be(id);
        (await app.PostAsync("/api/auth/login", new { email, password = AuthApp.Password })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await app.RefreshAsync(attackerSession.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ProvidersJsonAsync(app, login.AccessToken)).Should().Be("{\"providers\":[\"GOOGLE\"]}");
    }

    [Fact]
    public async Task Google_preHijackThenDeleteAccount_victimStillGetsInWithGoogle_andTheAttackerIsLockedOut()
    {
        // Opus bulgusu 7: saldırgan kurbanın e-postasıyla kayıt olur, giriş yapar ve hesabı SİLMEYE ALIR; amaç kurbanın Google ile girişini
        // 403 ACCOUNT_PENDING_DELETION'a düşürmek. Hesap doğrulanmamış olduğundan Google girişi devralır ve silinme isteği kalkar.
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (id, email) = await app.RegisterAsync();
        var attacker = await app.LoginAsync(email);
        var delete = await app.PostAsync("/api/auth/delete-account", new { currentPassword = AuthApp.Password }, bearer: attacker.AccessToken);
        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await db.ScalarAsync<DateTimeOffset?>("SELECT deleted_at FROM users WHERE id = @id", ("id", id))).Should().NotBeNull();

        var victim = await app.GoogleLoginAsync(app.GoogleToken("g-sub-victim", email));

        (await app.MeAsync(victim.AccessToken)).GetProperty("id").GetInt64().Should().Be(id);
        (await db.ScalarAsync<DateTimeOffset?>("SELECT deleted_at FROM users WHERE id = @id", ("id", id))).Should().BeNull();
        // saldırganın şifresi ve oturumu gitti
        (await app.PostAsync("/api/auth/login", new { email, password = AuthApp.Password })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await app.RefreshAsync(attacker.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ProvidersJsonAsync(app, victim.AccessToken)).Should().Be("{\"providers\":[\"GOOGLE\"]}");
    }

    [Fact]
    public async Task Google_verifiedAccountPendingDeletion_stays403AccountPendingDeletion()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var (_, email) = await app.RegisterVerifiedAsync();
        var session = await app.LoginAsync(email);
        (await app.PostAsync("/api/auth/delete-account", new { currentPassword = AuthApp.Password }, bearer: session.AccessToken))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var response = await app.PostAsync("/api/auth/google", new { idToken = app.GoogleToken("g-sub-owner", email) });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await AuthApp.JsonAsync(response)).GetProperty("code").GetString().Should().Be("ACCOUNT_PENDING_DELETION");
    }

    [Fact]
    public async Task Google_invalidTokens_return401WithCode()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var otherKey = new Microsoft.IdentityModel.Tokens.RsaSecurityKey(System.Security.Cryptography.RSA.Create(2048)) { KeyId = "google-key" };

        var tokens = new Dictionary<string, string>
        {
            ["çöp"] = "bu-bir-jwt-degil",
            ["başka anahtar"] = app.GoogleToken("s", "x@example.com", key: otherKey),
            ["başka audience"] = app.GoogleToken("s", "x@example.com", audience: "baska-uygulama"),
            ["email doğrulanmamış"] = app.GoogleToken("s", "x@example.com", emailVerified: false),
        };
        foreach (var (name, token) in tokens)
        {
            var response = await app.PostAsync("/api/auth/google", new { idToken = token });
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, name);
            (await response.Content.ReadAsStringAsync()).Should().Be(
                "{\"detail\":\"Google sign-in failed\",\"status\":401,\"title\":\"Authentication Failed\","
                + "\"code\":\"GOOGLE_TOKEN_INVALID\"}", name);
            response.Headers.Contains("Set-Cookie").Should().BeFalse(name);
        }
        (await db.ScalarAsync<long>("SELECT count(*) FROM users")).Should().Be(0);
    }

    [Fact]
    public async Task Google_withoutClientId_returns503_whileEverythingElseWorks()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db, googleConfigured: false);

        var response = await app.PostAsync("/api/auth/google", new { idToken = app.GoogleToken("s", "x@example.com") });
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"Google sign-in is not available\",\"status\":503,\"title\":\"Service Unavailable\","
            + "\"code\":\"GOOGLE_SIGN_IN_UNAVAILABLE\"}");
        (await app.PostAsync("/api/auth/google/restore", new { idToken = "x" })).StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);

        var (_, email) = await app.RegisterVerifiedAsync();
        (await app.PostAsync("/api/auth/login", new { email, password = AuthApp.Password })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Google_onlyAccount_setsFirstPassword_deletesAndRestoresWithGoogle()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var app = AuthApp.Create(db);
        var email = "google.kullanici@example.com";
        var login = await app.GoogleLoginAsync(app.GoogleToken("g-sub-4", email));

        // şifresiz hesap: şifre ile hassas işlem 400; Google token'ı ile ilk şifre belirlenir (204), TÜM oturumlar kapanır
        (await app.PostAsync("/api/auth/change-password", new { currentPassword = "x", newPassword = AuthApp.NewPassword }, bearer: login.AccessToken))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await app.PostAsync("/api/auth/change-password", new { googleIdToken = app.GoogleToken("baska-sub", email), newPassword = AuthApp.NewPassword }, bearer: login.AccessToken))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);   // başkasının Google hesabı: reddedilir
        var setPassword = await app.PostAsync("/api/auth/change-password",
            new { googleIdToken = app.GoogleToken("g-sub-4", email), newPassword = AuthApp.NewPassword }, bearer: login.AccessToken);
        setPassword.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await app.RefreshAsync(login.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var passwordLogin = await app.LoginAsync(email, AuthApp.NewPassword);

        // Google ile hesap silme isteği (şifre yerine googleIdToken)
        var delete = await app.PostAsync("/api/auth/delete-account", new { googleIdToken = app.GoogleToken("g-sub-4", email) }, bearer: passwordLogin.AccessToken);
        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var pending = await app.PostAsync("/api/auth/google", new { idToken = app.GoogleToken("g-sub-4", email) });
        pending.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await AuthApp.JsonAsync(pending)).GetProperty("code").GetString().Should().Be("ACCOUNT_PENDING_DELETION");

        // google/restore: Bearer'sız 204; sonra Google girişi çalışır
        (await app.PostAsync("/api/auth/google/restore", new { idToken = app.GoogleToken("bilinmeyen-sub", email) })).StatusCode
            .Should().Be(HttpStatusCode.Unauthorized);
        var restore = await app.PostAsync("/api/auth/google/restore", new { idToken = app.GoogleToken("g-sub-4", email) });
        restore.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await app.PostAsync("/api/auth/google", new { idToken = app.GoogleToken("g-sub-4", email) })).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
