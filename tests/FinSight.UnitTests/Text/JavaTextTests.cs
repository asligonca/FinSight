using FinSight.SharedKernel.Text;

namespace FinSight.UnitTests.Text;

public class JavaTextTests
{
    [Fact]
    public void Lower_turkishDottedCapitalI_becomesIPlusCombiningDot()
    {
        // Java "İ".toLowerCase(Locale.ROOT) = "i̇" (iki karakter); .NET 1:1 eşleme bunu vermez
        JavaCase.Lower("İSTANBUL@EXAMPLE.COM").Should().Be("i̇stanbul@example.com");
    }

    [Fact]
    public void Lower_asciiAndOrdinaryLetters_behaveLikeInvariantLowerCase()
    {
        JavaCase.Lower("Ayşe.Yılmaz+Tag@Example.COM").Should().Be("ayşe.yılmaz+tag@example.com");
        JavaCase.Lower("ÇĞÖÜ").Should().Be("çğöü");
        JavaCase.Lower("I").Should().Be("i");   // Locale.ROOT: noktasız ı üretmez
    }

    [Fact]
    public void Lower_greekSigma_usesFinalFormAtWordEnd()
    {
        JavaCase.Lower("ΟΔΟΣ").Should().Be("οδος");
        JavaCase.Lower("ΣΟΦΟΣ").Should().Be("σοφος");
        JavaCase.Lower("Σ").Should().Be("σ");   // tek başına: önünde harf yok
    }

    [Fact]
    public void Lower_supplementaryCharacters_areHandledAsWholeCodePoints()
    {
        // Deseret capital long I (U+10400) -> small (U+10428)
        JavaCase.Lower("\U00010400").Should().Be("\U00010428");
    }

    [Fact]
    public void Lower_emptyString_returnsEmpty()
    {
        JavaCase.Lower("").Should().BeEmpty();
    }

    [Theory]
    [InlineData("  a  ", "a")]
    [InlineData("\t\n a b \u0001", "a b")]
    [InlineData(" a ", " a ")]        // trim() NBSP'yi atmaz (> U+0020)
    [InlineData(" a ", " a ")]        // em space de atılmaz
    [InlineData("", "")]
    public void Trim_removesOnlyCharsUpToSpace(string input, string expected)
    {
        JavaString.Trim(input).Should().Be(expected);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("\t\r\n", true)]
    [InlineData(" ", true)]            // em space: Character.isWhitespace true
    [InlineData("\u001F", true)]            // unit separator: true
    [InlineData(" ", false)]           // NBSP: false
    [InlineData(" ", false)]
    [InlineData(" ", false)]
    [InlineData(" a ", false)]
    public void IsBlank_followsCharacterIsWhitespace(string input, bool expected)
    {
        JavaString.IsBlank(input).Should().Be(expected);
    }

    [Fact]
    public void IsBlank_null_isFalse()
    {
        JavaString.IsBlank(null).Should().BeFalse();
    }
}
