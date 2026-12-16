using FinSight.Modules.Finance.Services.Import;

namespace FinSight.UnitTests.Finance.Import;

public class TransferHintsTests
{
    [Theory]
    [InlineData("Ayşe Yılmaz - Akbank")]
    [InlineData("Elif Çağlan - T.C. Ziraat Bankası")]
    [InlineData("Mehmet Demir - Yapı Kredi")]
    [InlineData("EFT - Can Kaya")]
    [InlineData("FAST ödeme Ali Veli")]
    [InlineData("Gelen havale")]
    [InlineData("Zeynep Ak / Enpara")]
    public void LooksLikeTransfer_personAndBankOrTransferWord_isTrue(string description)
    {
        TransferHints.LooksLikeTransfer(description).Should().BeTrue();
    }

    [Theory]
    [InlineData("Migros Erasta Avm")]
    [InlineData("YDS NETFLIX.COM XXXX 9224")]
    [InlineData("Breakfast Club")]
    [InlineData("Uber Eats Yemek")]
    [InlineData("Steak House")]
    [InlineData(null)]
    public void LooksLikeTransfer_shopping_isFalse(string? description)
    {
        TransferHints.LooksLikeTransfer(description).Should().BeFalse();
    }

    [Fact]
    public void Category_prefersATransferCategoryThenDiger()
    {
        TransferHints.Category([(1, "Market"), (2, "Diğer"), (3, "Havale")]).Should().Be(3);
        TransferHints.Category([(1, "Market"), (2, "Diğer")]).Should().Be(2);
        TransferHints.Category([(1, "Market")]).Should().BeNull();
    }
}
