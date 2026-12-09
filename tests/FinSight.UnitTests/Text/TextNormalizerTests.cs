using FinSight.SharedKernel.Text;

namespace FinSight.UnitTests.Text;

public class TextNormalizerTests
{
    [Fact]
    public void Lower_turkishDottedCapitalI_becomesIPlusCombiningDot()
    {
        TextNormalizer.Lower("İSTANBUL@EXAMPLE.COM").Should().Be("i̇stanbul@example.com");
    }

    [Fact]
    public void Lower_asciiAndOrdinaryLetters_behaveLikeInvariantLowerCase()
    {
        TextNormalizer.Lower("Ayşe.Yılmaz+Tag@Example.COM").Should().Be("ayşe.yılmaz+tag@example.com");
        TextNormalizer.Lower("ÇĞÖÜ").Should().Be("çğöü");
        TextNormalizer.Lower("I").Should().Be("i");
    }

    [Fact]
    public void Lower_greekSigma_usesFinalFormAtWordEnd()
    {
        TextNormalizer.Lower("ΟΔΟΣ").Should().Be("οδος");
        TextNormalizer.Lower("ΣΟΦΟΣ").Should().Be("σοφος");
        TextNormalizer.Lower("Σ").Should().Be("σ");
    }

    [Fact]
    public void Lower_supplementaryCharacters_areHandledAsWholeCodePoints()
    {
        TextNormalizer.Lower("\U00010400").Should().Be("\U00010428");
    }

    [Fact]
    public void Lower_emptyString_returnsEmpty()
    {
        TextNormalizer.Lower("").Should().BeEmpty();
    }

    [Theory]
    [InlineData("  a  ", "a")]
    [InlineData("\t\n a b \u0001", "a b")]
    [InlineData(" a ", " a ")]
    [InlineData(" a ", " a ")]
    [InlineData("", "")]
    public void Trim_removesOnlyCharsUpToSpace(string input, string expected)
    {
        TextNormalizer.Trim(input).Should().Be(expected);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("\t\r\n", true)]
    [InlineData(" ", true)]
    [InlineData("\u001F", true)]
    [InlineData(" ", false)]
    [InlineData(" ", false)]
    [InlineData(" ", false)]
    [InlineData(" a ", false)]
    public void IsBlank_followsCharacterIsWhitespace(string input, bool expected)
    {
        TextNormalizer.IsBlank(input).Should().Be(expected);
    }

    [Fact]
    public void IsBlank_null_isFalse()
    {
        TextNormalizer.IsBlank(null).Should().BeFalse();
    }
}
