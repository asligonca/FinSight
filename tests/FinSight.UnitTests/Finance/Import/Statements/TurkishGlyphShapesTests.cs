using FinSight.Modules.Finance.Services.Import.Statements;

namespace FinSight.UnitTests.Finance.Import.Statements;

public class TurkishGlyphShapesTests
{
    private static bool[,] Ink(params string[] rows)
    {
        var ink = new bool[rows.Length, rows[0].Length];
        for (var y = 0; y < rows.Length; y++)
        {
            for (var x = 0; x < rows[y].Length; x++)
            {
                ink[y, x] = rows[y][x] == '#';
            }
        }
        return ink;
    }

    [Fact]
    public void Classify_bar_isDotlessI()
    {
        TurkishGlyphShapes.Classify(Ink(".##.", ".##.", ".##.", ".##.", ".##.")).Should().Be('ı');
    }

    [Fact]
    public void Classify_barWithDotAbove_isDottedCapitalI()
    {
        TurkishGlyphShapes.Classify(Ink(".##.", "....", ".##.", ".##.", ".##.", ".##.", ".##.")).Should().Be('İ');
    }

    [Fact]
    public void Classify_wideLetterWithMarkBelow_isSCedilla()
    {
        TurkishGlyphShapes.Classify(Ink("#####", "#....", "#####", "....#", "#####", ".....", "..#..")).Should().Be(TurkishGlyphShapes.SCedilla);
    }

    [Fact]
    public void Classify_wideLetterWithMarkAbove_isGBreve()
    {
        TurkishGlyphShapes.Classify(Ink(".###.", ".....", "#####", "#...#", "#####", "....#", "#####")).Should().Be(TurkishGlyphShapes.GBreve);
    }

    [Fact]
    public void Classify_unknownShape_isNull()
    {
        TurkishGlyphShapes.Classify(Ink("#####", "#####")).Should().BeNull();
        TurkishGlyphShapes.Classify(Ink(".....", ".....")).Should().BeNull();
        TurkishGlyphShapes.IsBlank(Ink(".....", ".....")).Should().BeTrue();
    }

    [Theory]
    [InlineData("teekkür", "teşekkür")]
    [InlineData("ube", "Şube")]
    [InlineData("İLEM", "İŞLEM")]
    [InlineData("DOAN", "DOĞAN")]
    [InlineData("deil", "değil")]
    [InlineData("ARTI", "ARTIŞ")]
    public void ResolveCase_followsTheWord(string text, string expected)
    {
        TurkishGlyphShapes.ResolveCase(text).Should().Be(expected);
    }
}
