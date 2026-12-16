using System.Text.Json;
using FinSight.Modules.Finance.Controllers;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;

namespace FinSight.UnitTests.Finance;

public class CardRequestParserTests
{
    private readonly CardRequestParser _parser = new();

    private static JsonElement Raw(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private Dictionary<string, List<string>> CreateErrors(string json)
    {
        var act = () => _parser.ParseCreate(Raw(json));
        return act.Should().Throw<CardValidationException>().Which.Errors.ToDictionary(e => e.Key, e => e.Value);
    }

    [Fact]
    public void ParseCreate_valid_returnsTrimmedValues()
    {
        var card = _parser.ParseCreate(Raw("""{"type":"CREDIT","name":"  Axess ","bankName":"Akbank","lastFour":" 1234 ","color":"#c8102e","creditLimit":"50000.00","availableLimit":32500.5}"""));

        card.Should().Be(new NewCard(CardType.CREDIT, "Axess", "Akbank", "1234", "#C8102E", null, 50000m, 32500.5m));
    }

    [Fact]
    public void ParseCreate_missingRequired_reportsEach()
    {
        var errors = CreateErrors("{}");

        errors.Keys.Should().BeEquivalentTo(["type", "name", "bankName", "color"]);
    }

    [Theory]
    [InlineData("""{"type":"PREPAID"}""", "type", CardRequestParser.TypeInvalid)]
    [InlineData("""{"lastFour":"12345"}""", "lastFour", CardRequestParser.LastFourInvalid)]
    [InlineData("""{"lastFour":"abcd"}""", "lastFour", CardRequestParser.LastFourInvalid)]
    [InlineData("""{"color":"#12345"}""", "color", CardRequestParser.ColorInvalid)]
    [InlineData("""{"balance":1.001}""", "balance", CardRequestParser.AmountTooManyDecimals)]
    [InlineData("""{"balance":"abc"}""", "balance", CardRequestParser.AmountNotNumber)]
    [InlineData("""{"balance":true}""", "balance", CardRequestParser.AmountNotNumber)]
    [InlineData("""{"creditLimit":1000000000000}""", "creditLimit", CardRequestParser.AmountTooLarge)]
    [InlineData("""{"cvv":"123"}""", "cvv", "Field is unknown or cannot be updated here")]
    public void ParseCreate_invalidField_reportsMessage(string json, string field, string message)
    {
        CreateErrors(json)[field].Should().Contain(message);
    }

    [Fact]
    public void ParseUpdate_onlyGivenFields_andNullClearsLastFour()
    {
        var update = _parser.ParseUpdate(Raw("""{"lastFour":null,"availableLimit":10}"""));

        update.LastFour.Should().Be(new CardUpdate.Change<string?>(null));
        update.AvailableLimit.Should().Be(new CardUpdate.Change<decimal?>(10m));
        update.Name.Should().BeNull();
        update.Type.Should().BeNull();
        update.ChangesAmounts.Should().BeTrue();
    }

    [Fact]
    public void ParseUpdate_emptyBody_isRejected()
    {
        var act = () => _parser.ParseUpdate(Raw("{}"));

        act.Should().Throw<CardValidationException>().Which.Errors.Should().ContainKey("body");
    }

    [Theory]
    [InlineData("null", true, null)]
    [InlineData("5", true, 5L)]
    [InlineData("\"5\"", true, 5L)]
    [InlineData("0", false, null)]
    [InlineData("-3", false, null)]
    [InlineData("1.5", false, null)]
    public void ParseCardId_acceptsNullOrPositiveInteger(string json, bool valid, long? expected)
    {
        var errors = new Dictionary<string, List<string>>();

        var result = CardRequestParser.ParseCardId(Raw(json), errors);

        result.Valid.Should().Be(valid);
        result.Value.Should().Be(expected);
        errors.ContainsKey("cardId").Should().Be(!valid);
    }
}
