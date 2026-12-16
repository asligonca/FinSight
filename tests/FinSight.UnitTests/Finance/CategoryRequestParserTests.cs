using System.Text.Json;
using FinSight.Modules.Finance.Controllers;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;

namespace FinSight.UnitTests.Finance;

public class CategoryRequestParserTests
{
    private readonly CategoryRequestParser _parser = new();

    private static JsonElement Raw(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static string Valid(string? name = "Market", string? type = "EXPENSE", string? color = "#f57c00", string? icon = "cart")
    {
        var parts = new List<string>();
        void Add(string key, string? value)
        {
            if (value is not null)
            {
                parts.Add($"\"{key}\":{value}");
            }
        }
        Add("name", name is null ? null : JsonSerializer.Serialize(name));
        Add("type", type is null ? null : JsonSerializer.Serialize(type));
        Add("color", color is null ? null : JsonSerializer.Serialize(color));
        Add("icon", icon is null ? null : JsonSerializer.Serialize(icon));
        return "{" + string.Join(",", parts) + "}";
    }

    private static IReadOnlyDictionary<string, List<string>> ErrorsOf(Action act)
        => act.Should().Throw<CategoryValidationException>().Which.Errors;

    [Fact]
    public void ParseCreate_validBody_trimsNameAndUppercasesColor()
    {
        var result = _parser.ParseCreate(Raw(Valid(name: "  Market  ")));

        result.Should().Be(new NewCategory("Market", CategoryType.EXPENSE, "#F57C00", "cart"));
    }

    [Fact]
    public void ParseCreate_emptyObject_reportsEveryRequiredField()
    {
        var errors = ErrorsOf(() => _parser.ParseCreate(Raw("{}")));

        errors["name"].Should().Equal("Name is required");
        errors["type"].Should().Equal("Type is required");
        errors["color"].Should().Equal("Color is required");
        errors["icon"].Should().Equal("Icon is required");
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"   \"")]
    public void ParseCreate_nullOrBlankFields_areRequiredErrors(string literal)
    {
        var errors = ErrorsOf(() => _parser.ParseCreate(Raw($"{{\"name\":{literal},\"type\":{literal},\"color\":{literal},\"icon\":{literal}}}")));

        errors["name"].Should().Equal("Name is required");
        errors["type"].Should().Equal("Type is required");
        errors["color"].Should().Equal("Color is required");
        errors["icon"].Should().Equal("Icon is required");
    }

    [Fact]
    public void ParseCreate_nameLongerThan50_isRejected()
    {
        ErrorsOf(() => _parser.ParseCreate(Raw(Valid(name: new string('a', 51)))))["name"].Should().Equal("Name must be at most 50 characters");
    }

    [Fact]
    public void ParseCreate_nameOf50_isAccepted()
    {
        _parser.ParseCreate(Raw(Valid(name: new string('a', 50)))).Name.Should().HaveLength(50);
    }

    [Theory]
    [InlineData("income")]
    [InlineData("OTHER")]
    [InlineData("0")]
    public void ParseCreate_invalidType_isRejected(string type)
    {
        ErrorsOf(() => _parser.ParseCreate(Raw(Valid(type: type))))["type"].Should().Equal("Type must be INCOME or EXPENSE");
    }

    [Theory]
    [InlineData("red")]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("123456")]
    [InlineData("#GGGGGG")]
    public void ParseCreate_invalidColor_isRejected(string color)
    {
        ErrorsOf(() => _parser.ParseCreate(Raw(Valid(color: color))))["color"].Should().Equal("Color must be in #RRGGBB format");
    }

    [Fact]
    public void ParseCreate_unsupportedIcon_isRejected()
    {
        ErrorsOf(() => _parser.ParseCreate(Raw(Valid(icon: "rocket"))))["icon"].Should().Equal("Icon is not supported");
    }

    [Fact]
    public void ParseCreate_nonStringValues_areRejected()
    {
        var errors = ErrorsOf(() => _parser.ParseCreate(Raw("{\"name\":1,\"type\":true,\"color\":[],\"icon\":{}}")));

        errors["name"].Should().Equal("Must be a string");
        errors["type"].Should().Equal("Must be a string");
        errors["color"].Should().Equal("Must be a string");
        errors["icon"].Should().Equal("Must be a string");
    }

    [Fact]
    public void ParseCreate_unknownField_isRejected()
    {
        var errors = ErrorsOf(() => _parser.ParseCreate(Raw("{\"name\":\"A\",\"type\":\"INCOME\",\"color\":\"#000000\",\"icon\":\"tag\",\"archived\":true}")));

        errors.Should().ContainKey("archived").WhoseValue.Should().Equal("Field is unknown or cannot be updated here");
    }

    [Fact]
    public void ParseCreate_bodyThatIsNotAnObject_throwsJsonException()
    {
        var act = () => _parser.ParseCreate(Raw("[]"));

        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void ParseUpdate_onlySentFieldsAreSet()
    {
        var update = _parser.ParseUpdate(Raw("{\"name\":\" Yeni  \",\"color\":\"#abcdef\"}"));

        update.Name!.Value.Should().Be("Yeni");
        update.Color!.Value.Should().Be("#ABCDEF");
        update.Icon.Should().BeNull();
    }

    [Fact]
    public void ParseUpdate_icon_isParsed()
    {
        _parser.ParseUpdate(Raw("{\"icon\":\"gift\"}")).Icon!.Value.Should().Be("gift");
    }

    [Fact]
    public void ParseUpdate_emptyBody_isRejected()
    {
        ErrorsOf(() => _parser.ParseUpdate(Raw("{}")))["body"].Should().Equal("At least one field is required");
    }

    [Theory]
    [InlineData("type")]
    [InlineData("archived")]
    [InlineData("id")]
    [InlineData("whatever")]
    public void ParseUpdate_typeAndUnknownFields_areRejected(string field)
    {
        ErrorsOf(() => _parser.ParseUpdate(Raw($"{{\"{field}\":\"INCOME\"}}")))[field].Should().Equal("Field is unknown or cannot be updated here");
    }

    [Fact]
    public void ParseUpdate_nullAndInvalidValues_areRejected()
    {
        var errors = ErrorsOf(() => _parser.ParseUpdate(Raw("{\"name\":null,\"color\":\"x\",\"icon\":\"rocket\"}")));

        errors["name"].Should().Equal("Name is required");
        errors["color"].Should().Equal("Color must be in #RRGGBB format");
        errors["icon"].Should().Equal("Icon is not supported");
    }

    [Fact]
    public void ParseUpdate_nameTooLong_isRejected()
    {
        ErrorsOf(() => _parser.ParseUpdate(Raw($"{{\"name\":\"{new string('a', 51)}\"}}")))["name"].Should().Equal("Name must be at most 50 characters");
    }

    [Fact]
    public void ParseListQuery_defaults()
    {
        _parser.ParseListQuery(null, null).Should().Be(new CategoryListQuery(null, false));
    }

    [Fact]
    public void ParseListQuery_validValues()
    {
        _parser.ParseListQuery("INCOME", "true").Should().Be(new CategoryListQuery(CategoryType.INCOME, true));
    }

    [Theory]
    [InlineData("income")]
    [InlineData("")]
    [InlineData("1")]
    public void ParseListQuery_invalidType_isRejected(string type)
    {
        ErrorsOf(() => _parser.ParseListQuery(type, null))["type"].Should().Equal("Type must be INCOME or EXPENSE");
    }

    [Theory]
    [InlineData("yes")]
    [InlineData("TRUE")]
    [InlineData("")]
    public void ParseListQuery_invalidIncludeArchived_isRejected(string value)
    {
        ErrorsOf(() => _parser.ParseListQuery(null, value))["includeArchived"].Should().Equal("Must be true or false");
    }
}
