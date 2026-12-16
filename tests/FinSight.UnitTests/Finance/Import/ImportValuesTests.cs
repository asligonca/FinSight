using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Services.Import;

namespace FinSight.UnitTests.Finance.Import;

public class ImportValuesTests
{
    [Theory]
    [InlineData("13.12.2026", 2026, 12, 13)]
    [InlineData("3.2.2026", 2026, 2, 3)]
    [InlineData("2026-12-13", 2026, 12, 13)]
    [InlineData("13/12/2026", 2026, 12, 13)]
    [InlineData("13-12-2026", 2026, 12, 13)]
    [InlineData("2026/12/13", 2026, 12, 13)]
    [InlineData("13.12.2026 14:35", 2026, 12, 13)]
    [InlineData("13.12.2026 14:35:10", 2026, 12, 13)]
    [InlineData("2026-12-13T08:00:00", 2026, 12, 13)]
    [InlineData("  13.12.2026  ", 2026, 12, 13)]
    public void TryParseDate_supportedFormats_areRead(string raw, int year, int month, int day)
    {
        ImportValues.TryParseDate(raw, out var date).Should().BeTrue();

        date.Should().Be(new DateOnly(year, month, day));
    }

    [Theory]
    [InlineData("")]
    [InlineData("yarın")]
    [InlineData("32.01.2026")]
    [InlineData("13.13.2026")]
    [InlineData("12/2026")]
    public void TryParseDate_garbage_isRejected(string raw)
    {
        ImportValues.TryParseDate(raw, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("1.234,56", "1234.56")]
    [InlineData("-1.234,56", "-1234.56")]
    [InlineData("(45,00)", "-45.00")]
    [InlineData("1,234.56", "1234.56")]
    [InlineData("₺12,50", "12.50")]
    [InlineData("12 TL", "12")]
    [InlineData("12,50 TL", "12.50")]
    [InlineData("TRY 99.90", "99.90")]
    [InlineData("1.250", "1250")]
    [InlineData("1250", "1250")]
    [InlineData("1250,5", "1250.5")]
    [InlineData("0,99", "0.99")]
    [InlineData("+45", "45")]
    [InlineData("45-", "-45")]
    [InlineData("1.234.567,89", "1234567.89")]
    [InlineData("1 234,56", "1234.56")]
    [InlineData("-₺1.000,00", "-1000.00")]
    public void TryParseAmount_supportedFormats_areRead(string raw, string expected)
    {
        ImportValues.TryParseAmount(raw, out var amount).Should().BeTrue();

        amount.Should().Be(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-")]
    [InlineData("TL")]
    [InlineData("12abc")]
    [InlineData("1.2.3,4,5")]
    public void TryParseAmount_garbage_isRejected(string raw)
    {
        ImportValues.TryParseAmount(raw, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("Gelir", CategoryType.INCOME)]
    [InlineData("GELİR", CategoryType.INCOME)]
    [InlineData("income", CategoryType.INCOME)]
    [InlineData("Alacak", CategoryType.INCOME)]
    [InlineData("Gider", CategoryType.EXPENSE)]
    [InlineData("GİDER", CategoryType.EXPENSE)]
    [InlineData("expense", CategoryType.EXPENSE)]
    [InlineData("Borç", CategoryType.EXPENSE)]
    [InlineData("Harcama", CategoryType.EXPENSE)]
    public void ParseType_knownWords_areRead(string raw, CategoryType expected)
    {
        ImportValues.ParseType(raw).Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("transfer")]
    [InlineData("belirsiz")]
    public void ParseType_unknownWords_returnNull(string raw)
    {
        ImportValues.ParseType(raw).Should().BeNull();
    }

    [Theory]
    [InlineData("İşlem Tarihi", "islemtarihi")]
    [InlineData("AÇIKLAMA", "aciklama")]
    [InlineData(" Tutar (TL) ", "tutartl")]
    [InlineData("Kategori", "kategori")]
    [InlineData("Işık Öğüt Şç", "isikogutsc")]
    public void Key_foldsTurkishLettersAndDropsPunctuation(string raw, string expected)
    {
        ImportValues.Key(raw).Should().Be(expected);
    }

    [Fact]
    public void TextKey_isTrimmedSingleSpacedAndLowerCase()
    {
        ImportValues.TextKey("  A   B ").Should().Be("a b");
        ImportValues.TextKey(null).Should().BeEmpty();
    }

    [Fact]
    public void Fingerprint_sameInput_isStableLowerHexSha256()
    {
        var one = ImportValues.Fingerprint(new DateOnly(2026, 12, 13), CategoryType.EXPENSE, 50m, "Market", 1);
        var two = ImportValues.Fingerprint(new DateOnly(2026, 12, 13), CategoryType.EXPENSE, 50.00m, "  market ", 1);

        one.Should().Be(two);
        one.Should().HaveLength(64).And.MatchRegex("^[0-9a-f]{64}$");
    }

    [Fact]
    public void Fingerprint_differentField_changesTheHash()
    {
        var baseline = ImportValues.Fingerprint(new DateOnly(2026, 12, 13), CategoryType.EXPENSE, 50m, "Market", 1);

        ImportValues.Fingerprint(new DateOnly(2026, 12, 14), CategoryType.EXPENSE, 50m, "Market", 1).Should().NotBe(baseline);
        ImportValues.Fingerprint(new DateOnly(2026, 12, 13), CategoryType.INCOME, 50m, "Market", 1).Should().NotBe(baseline);
        ImportValues.Fingerprint(new DateOnly(2026, 12, 13), CategoryType.EXPENSE, 50.01m, "Market", 1).Should().NotBe(baseline);
        ImportValues.Fingerprint(new DateOnly(2026, 12, 13), CategoryType.EXPENSE, 50m, "Kira", 1).Should().NotBe(baseline);
        ImportValues.Fingerprint(new DateOnly(2026, 12, 13), CategoryType.EXPENSE, 50m, "Market", 2).Should().NotBe(baseline);
    }

    [Fact]
    public void Fingerprints_identicalRows_getIncreasingOccurrenceNumbers()
    {
        var day = new DateOnly(2026, 12, 13);

        var result = ImportValues.Fingerprints(
        [
            (day, CategoryType.EXPENSE, 50m, "Market"),
            (day, CategoryType.EXPENSE, 75m, "Market"),
            (day, CategoryType.EXPENSE, 50m, "market"),
            (day, CategoryType.EXPENSE, 50m, "Market"),
        ]);

        result.Should().HaveCount(4).And.OnlyHaveUniqueItems();
        result[0].Should().Be(ImportValues.Fingerprint(day, CategoryType.EXPENSE, 50m, "Market", 1));
        result[1].Should().Be(ImportValues.Fingerprint(day, CategoryType.EXPENSE, 75m, "Market", 1));
        result[2].Should().Be(ImportValues.Fingerprint(day, CategoryType.EXPENSE, 50m, "Market", 2));
        result[3].Should().Be(ImportValues.Fingerprint(day, CategoryType.EXPENSE, 50m, "Market", 3));
    }
}
