using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Services.Import;

namespace FinSight.UnitTests.Finance.Import;

public class CategoryKeywordsTests
{
    private static readonly List<(long Id, string Name)> Expense =
    [
        (1, "Market"), (2, "Faturalar"), (3, "Ulaşım"), (4, "Yeme içme"), (5, "Kira"), (6, "Sağlık"), (7, "Eğlence"), (8, "Giyim"), (9, "Diğer"),
    ];

    private static readonly List<(long Id, string Name)> Income = [(10, "Maaş"), (11, "Ek gelir"), (12, "Diğer")];

    [Theory]
    [InlineData("Migros Kadıköy", 1)]
    [InlineData("A101 Yeni Mağazacılık", 1)]
    [InlineData("BİM Mağazacılık", 1)]
    [InlineData("ŞOK Market", 1)]
    [InlineData("Getir", 1)]
    [InlineData("Getir Yemek", 4)]
    [InlineData("Uber Eats Yemek", 4)]
    [InlineData("Starbucks Bağdat Cad", 4)]
    [InlineData("Simit Sarayı", 4)]
    [InlineData("İSKİ Su Faturası", 2)]
    [InlineData("Enerjisa Elektrik", 2)]
    [InlineData("Turkcell Fatura", 2)]
    [InlineData("Shell Akaryakıt", 3)]
    [InlineData("BP Petrol", 3)]
    [InlineData("İstanbulkart Dolum", 3)]
    [InlineData("Uber Taksi", 3)]
    [InlineData("Kira - Ayşe Yılmaz - Akbank", 5)]
    [InlineData("Merkez Eczanesi", 6)]
    [InlineData("Mikon Medikal Optik", 6)]
    [InlineData("YDS NETFLIX.COM XXXX 9224", 7)]
    [InlineData("SPOTIFY P2", 7)]
    [InlineData("Mavi Giyim", 8)]
    [InlineData("LC Waikiki", 8)]
    public void Match_knownExpenseWords_pickTheCategory(string description, long expected)
    {
        CategoryKeywords.Match(description, CategoryType.EXPENSE, Expense).Should().Be(expected);
    }

    [Theory]
    [InlineData("Trendyol.com")]
    [InlineData("Bimeks Elektronik")]
    [InlineData("Sokak Lambası")]
    [InlineData(null)]
    public void Match_unknownText_isNull(string? description)
    {
        CategoryKeywords.Match(description, CategoryType.EXPENSE, Expense).Should().BeNull();
    }

    [Fact]
    public void Match_salary_isMaasForIncomeOnly()
    {
        CategoryKeywords.Match("Gelen EFT - Gamma Teknoloji Maaş", CategoryType.INCOME, Income).Should().Be(10);
        CategoryKeywords.Match("Maaş", CategoryType.EXPENSE, Expense).Should().BeNull();
    }

    [Fact]
    public void Match_categoryRenamedOrDeleted_isNull()
    {
        CategoryKeywords.Match("Migros", CategoryType.EXPENSE, [(9, "Diğer")]).Should().BeNull();
    }

    [Fact]
    public void Other_isTheDigerCategoryOfTheType()
    {
        CategoryKeywords.Other(Expense).Should().Be(9);
        CategoryKeywords.Other(Income).Should().Be(12);
        CategoryKeywords.Other([(1, "Market")]).Should().BeNull();
    }
}
