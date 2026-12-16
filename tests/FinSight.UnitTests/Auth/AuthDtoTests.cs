using System.Text.Json;
using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Events;
using FinSight.SharedKernel.Validation;
using FinSight.SharedKernel.Web;

namespace FinSight.UnitTests.Auth;

public class AuthDtoTests
{
    private const string LongPassword = "Cok-uzun-bir-sifre-123";

    private static Dictionary<string, List<string>> Validate(object model) => ObjectValidator.Validate(model);

    [Fact]
    public void RegisterRequest_valid_hasNoErrors()
    {
        Validate(new RegisterRequest("Ayşe", "Yılmaz", "ayse@example.com", LongPassword)).Should().BeEmpty();
        Validate(new RegisterRequest("Ayşe", null, "ayse@example.com", LongPassword)).Should().BeEmpty();
    }

    [Fact]
    public void RegisterRequest_invalid_reportsEveryFieldInDeclarationOrderWithMessages()
    {
        var errors = Validate(new RegisterRequest("  ", "", new string('a', 250) + "@example.com", "kisa"));

        errors.Keys.Should().Equal("firstName", "lastName", "email", "password");
        errors["firstName"].Should().Equal("First name is required");
        errors["lastName"].Should().Equal("Last name must be between 1 and 100 characters");
        errors["email"].Should().Contain("Email must be at most 255 characters");
        errors["password"].Should().Equal("Password must be between 8 and 72 characters");
    }

    [Fact]
    public void RegisterRequest_blankEmail_hasNotBlankMessage_andBadFormatHasFormatMessage()
    {
        Validate(new RegisterRequest("A", null, "  ", LongPassword))["email"].Should().Equal("Email is required", "Email format is invalid");
        Validate(new RegisterRequest("A", null, "bozuk", LongPassword))["email"].Should().Equal("Email format is invalid");
    }

    [Fact]
    public void RegisterRequest_passwordOver72Utf8Bytes_isRejectedEvenIfUnder72Chars()
    {
        var errors = Validate(new RegisterRequest("A", null, "a@example.com", new string('ş', 40)));

        errors["password"].Should().Equal("Password must be at most 72 bytes");

        Validate(new RegisterRequest("A", null, "a@example.com", new string('ş', 80)))["password"].Should().Equal("Password must be between 8 and 72 characters");
    }

    [Fact]
    public void RegisterAndChangePassword_withoutRequiredCharacters_areRejected()
    {
        Validate(new RegisterRequest("A", null, "a@example.com", "Rakamsiz-sifre"))["password"].Should().Equal("Password must contain an uppercase letter, a lowercase letter and a digit");
        Validate(new ChangePasswordRequest("eski", null, "Rakamsiz-sifre"))["newPassword"].Should().Equal("Password must contain an uppercase letter, a lowercase letter and a digit");
    }

    [Fact]
    public void RegisterRequest_toString_hidesPassword()
    {
        new RegisterRequest("Ayşe", "Yılmaz", "ayse@example.com", LongPassword).ToString()
            .Should().Be("RegisterRequest{firstName='Ayşe', lastName='Yılmaz', email='ayse@example.com', password='[****************]'}");
    }

    [Fact]
    public void LoginRequest_blankFields_reportMessages_andToStringHidesPassword()
    {
        var errors = Validate(new LoginRequest("", " "));

        errors["email"].Should().Equal("Email is required");
        errors["password"].Should().Equal("Password is required");
        new LoginRequest("a@b.com", "sir").ToString().Should().Be("LoginRequest[email=a@b.com, password=***]");
    }

    [Fact]
    public void GoogleLoginRequest_blankToken_isRejected_andToStringHidesToken()
    {
        Validate(new GoogleLoginRequest(" "))["idToken"].Should().Equal("Google ID token is required");
        new GoogleLoginRequest("x").ToString().Should().Be("GoogleLoginRequest[idToken=***]");
    }

    [Fact]
    public void ChangePasswordRequest_validation_andReauthenticationKey()
    {
        Validate(new ChangePasswordRequest("eski", null, LongPassword)).Should().BeEmpty();
        Validate(new ChangePasswordRequest(null, "google", LongPassword)).Should().BeEmpty();

        var errors = Validate(new ChangePasswordRequest(" ", null, "kisa"));

        errors.Keys.Should().Equal("newPassword", "reauthenticationProvided");
        errors["newPassword"].Should().Equal("Password must be between 8 and 72 characters");
        errors["reauthenticationProvided"].Should().Equal("Current password or Google ID token is required");
        new ChangePasswordRequest("a", "b", "c").ToString()
            .Should().Be("ChangePasswordRequest[currentPassword=***, googleIdToken=***, newPassword=***]");
    }

    [Fact]
    public void ChangeEmailRequest_validation_andToStringShowsOnlyNewEmail()
    {
        var errors = Validate(new ChangeEmailRequest(null, null, "bozuk"));

        errors.Keys.Should().Equal("newEmail", "reauthenticationProvided");
        errors["newEmail"].Should().Equal("Email format is invalid");
        Validate(new ChangeEmailRequest("x", null, " "))["newEmail"].Should().Equal("New email is required", "Email format is invalid");
        new ChangeEmailRequest("a", "b", "y@z.com").ToString()
            .Should().Be("ChangeEmailRequest[currentPassword=***, googleIdToken=***, newEmail=y@z.com]");
    }

    [Fact]
    public void ConfirmPasswordRequest_requiresPasswordOrGoogleToken()
    {
        Validate(new ConfirmPasswordRequest("p", null)).Should().BeEmpty();
        Validate(new ConfirmPasswordRequest(null, "g")).Should().BeEmpty();
        Validate(new ConfirmPasswordRequest(" ", null)).Should().BeEmpty();
        Validate(new ConfirmPasswordRequest("  ", "")).Keys.Should().Equal("reauthenticationProvided");
        new ConfirmPasswordRequest("a", "b").ToString().Should().Be("ConfirmPasswordRequest[currentPassword=***, googleIdToken=***]");
    }

    [Fact]
    public void ReauthenticationProvided_isNotPartOfJson()
    {
        var json = JsonSerializer.Serialize(new ConfirmPasswordRequest("p", null), FinSightJson.Default);

        json.Should().Be("""{"currentPassword":"p","googleIdToken":null}""");
        var parsed = JsonSerializer.Deserialize<ChangeEmailRequest>("""{"currentPassword":"p","newEmail":"a@b.com","reauthenticationProvided":false}""", FinSightJson.Default);
        parsed!.ReauthenticationProvided.Should().BeTrue();
    }

    [Fact]
    public void ResponsesSerializeWithExpectedFieldOrderAndEnumNames()
    {
        var options = FinSightJson.Default;

        JsonSerializer.Serialize(new LoginResponse("tok", "Bearer", 300), options).Should().Be("""{"accessToken":"tok","tokenType":"Bearer","expiresIn":300}""");
        JsonSerializer.Serialize(new RegisterResponse("a@b.com"), options).Should().Be("""{"email":"a@b.com"}""");
        JsonSerializer.Serialize(new ProvidersResponse([AuthProvider.LOCAL, AuthProvider.GOOGLE]), options).Should().Be("""{"providers":["LOCAL","GOOGLE"]}""");
        JsonSerializer.Serialize(new ResendVerificationResponse(ResendResult.ALREADY_VERIFIED), options).Should().Be("""{"result":"ALREADY_VERIFIED"}""");
    }

    [Fact]
    public void SessionAndEventToStringsHideSecrets()
    {
        var refresh = new IssuedRefreshToken("raw", DateTimeOffset.Parse("2026-12-07T12:00:00Z"));

        new AuthSession("access", 300, refresh).ToString()
            .Should().Be("AuthSession[accessToken=***, expiresIn=300, refreshToken=IssuedRefreshToken[rawToken=***, expiresAt=2026-12-07T12:00:00Z]]");
        new VerificationEmailRequested(5, "a@b.com", "raw", VerificationPurpose.EMAIL_CHANGE).ToString()
            .Should().Be("VerificationEmailRequested[userId=5, purpose=EMAIL_CHANGE]");
        new EmailChangeNoticeRequested(5, "a@b.com", "c@d.com").ToString().Should().Be("EmailChangeNoticeRequested[userId=5]");
    }
}
