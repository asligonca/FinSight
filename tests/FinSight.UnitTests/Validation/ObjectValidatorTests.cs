using FinSight.SharedKernel.Validation;
using FinSight.UnitTests.Support;

namespace FinSight.UnitTests.Validation;

public class ObjectValidatorTests
{
    // Parametre üzerinde yazılmış attribute (Java record bileşeni gibi) ve property: hedefli olan birlikte okunur
    private sealed record ParameterStyle([NotBlank("Name is required")] string? Name, [Size("Too long", Max = 3)] string? Code);

    private sealed record MultipleRules(
        [property: NotBlank("blank")]
        [property: Size("short", Min = 5)]
        string? Value);

    private sealed record Renamed
    {
        [System.Text.Json.Serialization.JsonPropertyName("full_name")]
        [NotBlank("Name is required")]
        public string? FullName { get; init; }
    }

    [Fact]
    public void Validate_validModel_returnsNoErrors()
    {
        var model = new SampleRegisterRequest("Ayşe", "Yılmaz", "ayse@example.com", "a-very-long-password");

        ObjectValidator.Validate(model).Should().BeEmpty();
    }

    [Fact]
    public void Validate_null_returnsNoErrors()
    {
        ObjectValidator.Validate(null).Should().BeEmpty();
    }

    [Fact]
    public void Validate_javaRegisterRequestAllNull_reportsRequiredFieldsInDeclarationOrder()
    {
        var model = new SampleRegisterRequest(null, null, null, null);

        var errors = ObjectValidator.Validate(model);

        errors.Keys.Should().Equal("firstName", "email", "password");
        errors["firstName"].Should().Equal("First name is required");
        errors["email"].Should().Equal("Email is required");     // @Email null'ı geçerli sayar; @Size de
        errors["password"].Should().Equal("Password is required");
    }

    [Fact]
    public void Validate_blankEmptyStrings_reportNotBlankAndSizeMessagesInAttributeOrder()
    {
        var model = new SampleRegisterRequest("", "", "", "");

        var errors = ObjectValidator.Validate(model);

        errors.Keys.Should().Equal("firstName", "lastName", "email", "password");
        errors["firstName"].Should().Equal("First name is required");
        errors["lastName"].Should().Equal("Last name must be between 1 and 100 characters");
        errors["email"].Should().Equal("Email is required");       // "" için @Email geçerli, @Size(max) geçerli
        errors["password"].Should().Equal("Password is required", "Password must be between 15 and 72 characters");
    }

    [Fact]
    public void Validate_multipleViolationsOnOneField_keepAttributeOrder()
    {
        var errors = ObjectValidator.Validate(new SampleRegisterRequest("ok", "ok", "not-an-email", "short"));

        errors["email"].Should().Equal("Email format is invalid");
        errors["password"].Should().Equal("Password must be between 15 and 72 characters");
        errors.Should().NotContainKey("firstName");

        var both = ObjectValidator.Validate(new MultipleRules(" "));
        both["value"].Should().Equal("blank", "short");
    }

    [Fact]
    public void Validate_assertTrueProperty_isReportedUnderCamelCasePropertyName()
    {
        var errors = ObjectValidator.Validate(new SampleReauthRequest(null, "  "));

        errors.Should().ContainSingle().Which.Key.Should().Be("reauthenticationProvided");
        errors["reauthenticationProvided"].Should().Equal("Current password or Google ID token is required");
        ObjectValidator.Validate(new SampleReauthRequest("pw", null)).Should().BeEmpty();
        ObjectValidator.Validate(new SampleReauthRequest(null, "token")).Should().BeEmpty();
    }

    [Fact]
    public void Validate_parameterAttributes_areRead()
    {
        var errors = ObjectValidator.Validate(new ParameterStyle(" ", "toolong"));

        errors.Keys.Should().Equal("name", "code");
        errors["name"].Should().Equal("Name is required");
        errors["code"].Should().Equal("Too long");
    }

    [Fact]
    public void Validate_jsonPropertyName_isUsedAsFieldName()
    {
        ObjectValidator.Validate(new Renamed()).Keys.Should().Equal("full_name");
    }
}
