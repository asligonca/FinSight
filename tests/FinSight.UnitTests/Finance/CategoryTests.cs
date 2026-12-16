using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Entities;

namespace FinSight.UnitTests.Finance;

public class CategoryTests
{
    private static Category NewCategory(string name = "Market") => Category.Create(1, name, CategoryType.EXPENSE, "#F57C00", "cart");

    [Fact]
    public void Create_validArguments_setsAllFieldsAndStartsActive()
    {
        var category = Category.Create(7, "Market", CategoryType.EXPENSE, "#F57C00", "cart");

        category.UserId.Should().Be(7);
        category.Name.Should().Be("Market");
        category.Type.Should().Be(CategoryType.EXPENSE);
        category.Color.Should().Be("#F57C00");
        category.Icon.Should().Be("cart");
        category.IsArchived.Should().BeFalse();
        category.ArchivedAt.Should().BeNull();
    }

    [Fact]
    public void Create_nameWithOuterAndInnerWhitespace_trimsAndCollapses()
    {
        var category = NewCategory("  Yeme \t  içme \n ");

        category.Name.Should().Be("Yeme içme");
    }

    [Fact]
    public void Create_lowerCaseColor_storesUpperCase()
    {
        var category = Category.Create(1, "Market", CategoryType.EXPENSE, "#f57c00", "cart");

        category.Color.Should().Be("#F57C00");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void Create_blankName_throwsArgumentException(string name)
    {
        var act = () => NewCategory(name);

        act.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("name");
    }

    [Fact]
    public void Create_nullName_throwsArgumentNullException()
    {
        var act = () => NewCategory(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Create_nameOfMaxLength_isAccepted()
    {
        var category = NewCategory(new string('a', FinanceLimits.NameMax));

        category.Name.Should().HaveLength(FinanceLimits.NameMax);
    }

    [Fact]
    public void Create_nameLongerThanMax_throwsArgumentException()
    {
        var act = () => NewCategory(new string('a', FinanceLimits.NameMax + 1));

        act.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("name");
    }

    [Theory]
    [InlineData("")]
    [InlineData("F57C00")]
    [InlineData("#F57C0")]
    [InlineData("#F57C000")]
    [InlineData("#GGGGGG")]
    public void Create_invalidColor_throwsArgumentException(string color)
    {
        var act = () => Category.Create(1, "Market", CategoryType.EXPENSE, color, "cart");

        act.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("color");
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("CART")]
    public void Create_unsupportedIcon_throwsArgumentException(string icon)
    {
        var act = () => Category.Create(1, "Market", CategoryType.EXPENSE, "#F57C00", icon);

        act.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("icon");
    }

    [Fact]
    public void Rename_validName_normalizesAndReplacesName()
    {
        var category = NewCategory();

        category.Rename("  Süpermarket   alışverişi ");

        category.Name.Should().Be("Süpermarket alışverişi");
    }

    [Fact]
    public void Rename_blankName_throwsAndKeepsPreviousName()
    {
        var category = NewCategory();

        var act = () => category.Rename("  ");

        act.Should().Throw<ArgumentException>();
        category.Name.Should().Be("Market");
    }

    [Fact]
    public void ChangeColor_lowerCase_storesUpperCase()
    {
        var category = NewCategory();

        category.ChangeColor("#abcdef");

        category.Color.Should().Be("#ABCDEF");
    }

    [Fact]
    public void ChangeColor_invalid_throwsAndKeepsPreviousColor()
    {
        var category = NewCategory();

        var act = () => category.ChangeColor("red");

        act.Should().Throw<ArgumentException>();
        category.Color.Should().Be("#F57C00");
    }

    [Fact]
    public void ChangeIcon_everyAllowedIcon_isAccepted()
    {
        var category = NewCategory();

        foreach (var icon in CategoryIcons.All)
        {
            category.ChangeIcon(icon);

            category.Icon.Should().Be(icon);
        }
    }

    [Fact]
    public void ChangeIcon_unsupported_throwsAndKeepsPreviousIcon()
    {
        var category = NewCategory();

        var act = () => category.ChangeIcon("rocket");

        act.Should().Throw<ArgumentException>();
        category.Icon.Should().Be("cart");
    }

    [Fact]
    public void Archive_active_setsArchivedAtInUtc()
    {
        var category = NewCategory();
        var now = new DateTimeOffset(2026, 3, 4, 15, 0, 0, TimeSpan.FromHours(3));

        category.Archive(now);

        category.IsArchived.Should().BeTrue();
        category.ArchivedAt.Should().Be(now);
        category.ArchivedAt!.Value.Offset.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Archive_calledTwice_keepsFirstTime()
    {
        var category = NewCategory();
        var first = new DateTimeOffset(2026, 3, 4, 12, 0, 0, TimeSpan.Zero);

        category.Archive(first);
        category.Archive(first.AddDays(5));

        category.ArchivedAt.Should().Be(first);
    }

    [Fact]
    public void Unarchive_archived_clearsArchivedAt()
    {
        var category = NewCategory();
        category.Archive(new DateTimeOffset(2026, 3, 4, 12, 0, 0, TimeSpan.Zero));

        category.Unarchive();

        category.IsArchived.Should().BeFalse();
        category.ArchivedAt.Should().BeNull();
    }

    [Fact]
    public void Unarchive_active_isNoOp()
    {
        var category = NewCategory();

        category.Unarchive();

        category.ArchivedAt.Should().BeNull();
    }
}
