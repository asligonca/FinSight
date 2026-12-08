using System.Text.Json;
using FinSight.Modules.User.Controllers;
using FinSight.Modules.User.Dtos;
using FinSight.Modules.User.Exceptions;
using FinSight.UnitTests.Support;

namespace FinSight.UnitTests.Users;

// Java ProfilePatchParserTest (Map<String,Object> -> ham JSON nesnesi)
public class ProfilePatchParserTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-07T12:00:00Z");
    private readonly ProfilePatchParser _parser = new(TestClock.Create(Now));

    // Java body(k1, v1, ...) yardımcısının karşılığı: değerler JSON'a yazılır (null -> null, string, sayı, bool)
    private static JsonElement Body(params object?[] keyValues)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            for (var i = 0; i < keyValues.Length; i += 2)
            {
                writer.WritePropertyName((string)keyValues[i]!);
                JsonSerializer.Serialize(writer, keyValues[i + 1]);
            }
            writer.WriteEndObject();
        }
        return Raw(System.Text.Encoding.UTF8.GetString(stream.ToArray()));
    }

    private static JsonElement Raw(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private Dictionary<string, List<string>> ErrorsOf(JsonElement body)
        => (Dictionary<string, List<string>>)CatchProfileValidation(body).Errors;

    private ProfileValidationException CatchProfileValidation(JsonElement body)
    {
        var act = () => _parser.Parse(body);
        return act.Should().Throw<ProfileValidationException>().Which;
    }

    [Fact]
    public void Parse_emptyBody_changesNothing()
    {
        _parser.Parse(Body()).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void Parse_onlyFirstName_leavesOtherFieldsUntouched()
    {
        var update = _parser.Parse(Body("firstName", "  Ayşe "));

        // gönderilmeyen alanlar null (= dokunma), gönderilen trim'lenmiş
        update.FirstName!.Value.Should().Be("Ayşe");
        update.LastName.Should().BeNull();
        update.Phone.Should().BeNull();
        update.Birthday.Should().BeNull();
    }

    [Fact]
    public void Parse_explicitNullOrBlank_meansClearTheField()
    {
        var update = _parser.Parse(Body("lastName", null, "phone", "", "birthday", "   "));

        // Change var ama değeri null = temizle (gönderilmemekten FARKLI)
        update.LastName.Should().NotBeNull();
        update.LastName!.Value.Should().BeNull();
        update.Phone!.Value.Should().BeNull();
        update.Birthday!.Value.Should().BeNull();
    }

    [Fact]
    public void Parse_validValues_areParsed()
    {
        var update = _parser.Parse(Body("phone", "+905551234567", "birthday", "1995-04-20", "lastName", "Yılmaz"));

        update.Phone!.Value.Should().Be("+905551234567");
        update.Birthday!.Value.Should().Be(new DateOnly(1995, 4, 20));
        update.LastName!.Value.Should().Be("Yılmaz");
    }

    [Fact]
    public void Parse_firstNameNullOrBlank_isRejectedBecauseItIsRequired()
    {
        ErrorsOf(Body("firstName", null)).Should().ContainKey("firstName");
        ErrorsOf(Body("firstName", "  ")).Should().ContainKey("firstName");
    }

    [Fact]
    public void Parse_tooLongName_isRejected()
    {
        ErrorsOf(Body("firstName", new string('a', 101))).Should().ContainKey("firstName");
        ErrorsOf(Body("lastName", new string('a', 101))).Should().ContainKey("lastName");
        _parser.Parse(Body("lastName", new string('a', 100))).LastName!.Value.Should().HaveLength(100);
    }

    [Theory]
    [InlineData("05551234567")]
    [InlineData("+0551234567")]
    [InlineData("+90 555 123 45 67")]
    [InlineData("+12345")]
    [InlineData("abc")]
    [InlineData("+9055512345678901")]
    public void Parse_invalidPhoneFormats_areRejected(string bad)
    {
        ErrorsOf(Body("phone", bad)).Should().ContainKey("phone", bad);
    }

    [Fact]
    public void Parse_invalidBirthdays_areRejected()
    {
        ErrorsOf(Body("birthday", "20-04-1995")).Should().ContainKey("birthday");   // format
        ErrorsOf(Body("birthday", "1995-02-30")).Should().ContainKey("birthday");   // olmayan gün
        ErrorsOf(Body("birthday", "2026-12-07")).Should().ContainKey("birthday");   // bugün: geçmişte değil
        ErrorsOf(Body("birthday", "2030-01-01")).Should().ContainKey("birthday");   // gelecek
        ErrorsOf(Body("birthday", "1899-12-31")).Should().ContainKey("birthday");   // absürt
    }

    [Fact]
    public void Parse_yesterdayAsBirthday_isAccepted()
    {
        _parser.Parse(Body("birthday", "2026-12-06")).Birthday!.Value.Should().Be(new DateOnly(2026, 12, 6));
    }

    [Fact]
    public void Parse_nonStringValues_areRejected()
    {
        ErrorsOf(Body("firstName", 42)).Should().ContainKey("firstName");
        ErrorsOf(Body("phone", true)).Should().ContainKey("phone");
        ErrorsOf(Body("birthday", 19950420)).Should().ContainKey("birthday");
    }

    [Fact]
    public void Parse_fieldsThatMustNotBeUpdatedHere_areRejectedNotSilentlyIgnored()
    {
        // email (ayrı doğrulamalı akış), id, emailVerified... mass-assignment denemeleri
        var errors = ErrorsOf(Body("email", "x@example.com", "id", 99, "emailVerified", true, "firstName", "Ayşe"));

        errors.Keys.Should().BeEquivalentTo(["email", "id", "emailVerified"]);
    }

    [Fact]
    public void Parse_multipleProblems_areAllReportedTogether()
    {
        ErrorsOf(Body("firstName", null, "phone", "x", "birthday", "yanlis")).Keys.Should().BeEquivalentTo(["firstName", "phone", "birthday"]);
    }

    [Fact]
    public void Parse_validationException_isTheThrownType()
    {
        var act = () => _parser.Parse(Body("phone", "x"));

        act.Should().Throw<ProfileValidationException>();
    }

    // ---------- Java testinde olmayan: Jackson Map semantiği ve C# özel durumları ----------

    [Fact]
    public void Parse_errorsFollowDocumentOrder()
    {
        var errors = ErrorsOf(Raw("""{"zzz":1,"birthday":"x","phone":"y","firstName":null,"aaa":2}"""));

        errors.Keys.Should().Equal("zzz", "birthday", "phone", "firstName", "aaa");
    }

    [Fact]
    public void Parse_duplicateKey_lastValueWinsButKeepsFirstPosition()
    {
        // LinkedHashMap.put: değer son geleninki, sıra ilk görüldüğü yer
        var update = _parser.Parse(Raw("""{"phone":"x","phone":"+905551234567","lastName":"A"}"""));
        update.Phone!.Value.Should().Be("+905551234567");

        var errors = ErrorsOf(Raw("""{"phone":"+905551234567","firstName":null,"phone":"bad"}"""));
        errors.Keys.Should().Equal("phone", "firstName");
        errors["phone"].Should().Equal("Phone must be in E.164 format, e.g. +905551234567");
    }

    [Fact]
    public void Parse_errorMessages_areTheJavaOnes()
    {
        ErrorsOf(Body("firstName", null))["firstName"].Should().Equal("First name is required");
        ErrorsOf(Body("firstName", new string('a', 101)))["firstName"].Should().Equal("Must be at most 100 characters");
        ErrorsOf(Body("lastName", 5))["lastName"].Should().Equal("Must be a string");
        ErrorsOf(Body("phone", "1"))["phone"].Should().Equal("Phone must be in E.164 format, e.g. +905551234567");
        ErrorsOf(Body("birthday", "x"))["birthday"].Should().Equal("Birthday must be a date in YYYY-MM-DD format");
        ErrorsOf(Body("birthday", "2030-01-01"))["birthday"].Should().Equal("Birthday must be in the past");
        ErrorsOf(Body("birthday", "1899-12-31"))["birthday"].Should().Equal("Birthday is too far in the past");
        ErrorsOf(Body("email", "a@b.c"))["email"].Should().Equal("Field is unknown or cannot be updated here");
    }

    [Fact]
    public void Parse_trimUsesJavaSemantics_controlCharactersAreStrippedButNbspIsNot()
    {
        // String.trim(): U+0020 ve altı atılır; NBSP (U+00A0) atılmaz
        _parser.Parse(Body("firstName", "\t Ayşe\n")).FirstName!.Value.Should().Be("Ayşe");
        _parser.Parse(Body("firstName", "\u00A0Ayşe")).FirstName!.Value.Should().Be("\u00A0Ayşe");
    }

    [Fact]
    public void Parse_unicodeDigitsInPhone_areRejectedLikeJavaAsciiDigits()
    {
        // Java \d yalnız ASCII; .NET \d Arapça-Hint rakamlarını da eşlerdi
        ErrorsOf(Body("phone", "+٩٠٥٥٥١٢٣٤٥٦٧")).Should().ContainKey("phone");
    }

    [Theory]
    [InlineData("1900-01-01", true)]
    [InlineData("2000-02-29", true)]
    [InlineData("1900-02-29", false)]    // 1900 artık yıl değil
    [InlineData("1995-4-20", false)]
    [InlineData("1995-04-2", false)]
    [InlineData("95-04-20", false)]
    [InlineData("1995/04/20", false)]
    [InlineData("1995-13-01", false)]
    [InlineData("1995-00-10", false)]
    [InlineData("1995-04-00", false)]
    [InlineData("1995-04-31", false)]
    [InlineData("+1995-04-20", false)]   // 4 haneli yılda '+' katı modda reddedilir
    [InlineData("-0000-01-01", false)]   // eksi sıfır yıl
    [InlineData("١٩٩٥-٠٤-٢٠", false)]   // ASCII dışı rakamlar
    public void Parse_birthdayFormat_followsStrictIsoLocalDate(string value, bool valid)
    {
        if (valid)
        {
            _parser.Parse(Body("birthday", value)).Birthday!.Value.Should().NotBeNull();
        }
        else
        {
            ErrorsOf(Body("birthday", value))["birthday"].Should().Equal("Birthday must be a date in YYYY-MM-DD format");
        }
    }

    [Fact]
    public void Parse_birthdayWithYearsOutsideDateOnlyRange_isClassifiedLikeJava()
    {
        // Java LocalDate yılı ±999999999: "+10000-01-01" geçerli ama gelecek, "-0001-01-01" geçerli ama çok eski
        ErrorsOf(Body("birthday", "+10000-01-01"))["birthday"].Should().Equal("Birthday must be in the past");
        ErrorsOf(Body("birthday", "-0001-01-01"))["birthday"].Should().Equal("Birthday is too far in the past");
        ErrorsOf(Body("birthday", "+00000-01-01"))["birthday"].Should().Equal("Birthday is too far in the past");
        ErrorsOf(Body("birthday", "+1000000000-01-01"))["birthday"].Should().Equal("Birthday must be a date in YYYY-MM-DD format");
    }

    [Fact]
    public void Parse_birthdayIsComparedWithTheUtcDateOfTheClock()
    {
        var parser = new ProfilePatchParser(TestClock.Create(DateTimeOffset.Parse("2026-12-07T23:59:59Z")));

        parser.Parse(Body("birthday", "2026-12-06")).Birthday!.Value.Should().Be(new DateOnly(2026, 12, 6));
        var act = () => parser.Parse(Body("birthday", "2026-12-07"));
        act.Should().Throw<ProfileValidationException>();
    }

    [Theory]
    [InlineData("[1,2,3]")]
    [InlineData("\"text\"")]
    [InlineData("42")]
    [InlineData("true")]
    [InlineData("null")]
    public void Parse_nonObjectBody_throwsJsonExceptionWhichBecomes400(string json)
    {
        var act = () => _parser.Parse(Raw(json));

        act.Should().Throw<JsonException>();
    }
}
