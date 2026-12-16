using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.Modules.Finance.Repositories;
using FinSight.Modules.Finance.Services;
using FinSight.SharedKernel.Persistence;
using FinSight.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Npgsql;
using CategoryEntity = FinSight.Modules.Finance.Entities.Category;

namespace FinSight.UnitTests.Finance;

public class CategoryServiceTests
{
    private readonly ICategoryRepository _categories = Substitute.For<ICategoryRepository>();
    private readonly Microsoft.Extensions.Time.Testing.FakeTimeProvider _clock = TestClock.Create();
    private readonly CategoryService _service;

    public CategoryServiceTests()
    {
        _service = new CategoryService(_categories, new PassThroughUnitOfWork(), _clock);
    }

    private static CategoryEntity Entity(string name = "Market", CategoryType type = CategoryType.EXPENSE, long userId = 1)
        => CategoryEntity.Create(userId, name, type, "#F57C00", "cart");

    private void Given(long userId, long id, CategoryEntity? category)
        => _categories.FindAsync(userId, id, Arg.Any<CancellationToken>()).Returns(category);

    private static DbUpdateException Violation(string sqlState, string constraint)
        => new("save failed", new PostgresException("boom", "ERROR", "ERROR", sqlState, constraintName: constraint));

    [Fact]
    public async Task Get_missingOrForeignCategory_throwsNotFound()
    {
        Given(1, 5, null);

        var act = () => _service.GetAsync(1, 5);

        await act.Should().ThrowAsync<CategoryNotFoundException>();
    }

    [Fact]
    public async Task Find_missingCategory_returnsNull()
    {
        Given(1, 5, null);

        (await _service.FindAsync(1, 5)).Should().BeNull();
    }

    [Fact]
    public async Task Find_existingCategory_returnsResponse()
    {
        Given(1, 5, Entity());

        var result = await _service.FindAsync(1, 5);

        result!.Name.Should().Be("Market");
        result.Archived.Should().BeFalse();
        result.Icon.Should().Be("cart");
    }

    [Fact]
    public async Task Create_savesTheEntity()
    {
        var result = await _service.CreateAsync(1, new NewCategory("  Spor  ", CategoryType.EXPENSE, "#112233", "ball"));

        result.Name.Should().Be("Spor");
        result.Color.Should().Be("#112233");
        result.Icon.Should().Be("ball");
        _categories.Received(1).Add(Arg.Is<CategoryEntity>(c => c.UserId == 1 && c.Name == "Spor"));
        await _categories.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_uniqueViolation_mapsToNameTaken()
    {
        _categories.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23505", "uk_categories_user_type_name"));

        var act = () => _service.CreateAsync(1, new NewCategory("Market", CategoryType.EXPENSE, "#112233", "cart"));

        await act.Should().ThrowAsync<CategoryNameTakenException>();
    }

    [Fact]
    public async Task Create_otherDatabaseError_isNotMapped()
    {
        _categories.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23505", "uk_something_else"));

        var act = () => _service.CreateAsync(1, new NewCategory("Market", CategoryType.EXPENSE, "#112233", "cart"));

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Update_changesOnlySentFields()
    {
        var entity = Entity();
        Given(1, 5, entity);

        var result = await _service.UpdateAsync(1, 5, new CategoryUpdate(new CategoryUpdate.Change<string>("Gıda"), null, new CategoryUpdate.Change<string>("gift")));

        result.Name.Should().Be("Gıda");
        result.Color.Should().Be("#F57C00");
        result.Icon.Should().Be("gift");
    }

    [Fact]
    public async Task Update_missingCategory_throwsNotFound()
    {
        Given(1, 5, null);

        var act = () => _service.UpdateAsync(1, 5, new CategoryUpdate(new CategoryUpdate.Change<string>("X"), null, null));

        await act.Should().ThrowAsync<CategoryNotFoundException>();
    }

    [Fact]
    public async Task Update_renameClash_mapsToNameTaken()
    {
        Given(1, 5, Entity());
        _categories.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23505", "uk_categories_user_type_name"));

        var act = () => _service.UpdateAsync(1, 5, new CategoryUpdate(new CategoryUpdate.Change<string>("Kira"), null, null));

        await act.Should().ThrowAsync<CategoryNameTakenException>();
    }

    [Fact]
    public async Task Archive_setsArchivedAtFromTheClock()
    {
        var entity = Entity();
        Given(1, 5, entity);

        await _service.ArchiveAsync(1, 5);

        entity.ArchivedAt.Should().Be(TestClock.Start);
        await _categories.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Archive_twice_keepsTheFirstTime()
    {
        var entity = Entity();
        Given(1, 5, entity);
        await _service.ArchiveAsync(1, 5);
        _clock.Advance(TimeSpan.FromHours(1));

        await _service.ArchiveAsync(1, 5);

        entity.ArchivedAt.Should().Be(TestClock.Start);
    }

    [Fact]
    public async Task Archive_missingCategory_throwsNotFound()
    {
        Given(1, 5, null);

        var act = () => _service.ArchiveAsync(1, 5);

        await act.Should().ThrowAsync<CategoryNotFoundException>();
    }

    [Fact]
    public async Task Unarchive_clearsArchivedAt()
    {
        var entity = Entity();
        entity.Archive(TestClock.Start);
        Given(1, 5, entity);

        await _service.UnarchiveAsync(1, 5);

        entity.ArchivedAt.Should().BeNull();
    }

    [Fact]
    public async Task Unarchive_activeCategory_isIdempotent()
    {
        var entity = Entity();
        Given(1, 5, entity);

        await _service.UnarchiveAsync(1, 5);

        entity.ArchivedAt.Should().BeNull();
    }

    [Fact]
    public async Task Unarchive_nameClash_mapsToNameTaken()
    {
        var entity = Entity();
        entity.Archive(TestClock.Start);
        Given(1, 5, entity);
        _categories.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23505", "uk_categories_user_type_name"));

        var act = () => _service.UnarchiveAsync(1, 5);

        await act.Should().ThrowAsync<CategoryNameTakenException>();
    }

    [Fact]
    public async Task Unarchive_missingCategory_throwsNotFound()
    {
        Given(1, 5, null);

        var act = () => _service.UnarchiveAsync(1, 5);

        await act.Should().ThrowAsync<CategoryNotFoundException>();
    }

    [Fact]
    public async Task Delete_removesTheEntity()
    {
        var entity = Entity();
        Given(1, 5, entity);

        await _service.DeleteAsync(1, 5);

        _categories.Received(1).Remove(entity);
    }

    [Fact]
    public async Task Delete_missingCategory_throwsNotFound()
    {
        Given(1, 5, null);

        var act = () => _service.DeleteAsync(1, 5);

        await act.Should().ThrowAsync<CategoryNotFoundException>();
    }

    [Fact]
    public async Task Delete_foreignKeyViolation_mapsToInUse()
    {
        Given(1, 5, Entity());
        _categories.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23503", "fk_transactions_category"));

        var act = () => _service.DeleteAsync(1, 5);

        await act.Should().ThrowAsync<CategoryInUseException>();
    }

    [Fact]
    public async Task Delete_otherForeignKeyViolation_isNotMapped()
    {
        Given(1, 5, Entity());
        _categories.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23503", "fk_other"));

        var act = () => _service.DeleteAsync(1, 5);

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task List_userWithoutCategories_seedsTwelveDefaults()
    {
        _categories.AnyAsync(1, Arg.Any<CancellationToken>()).Returns(false);
        _categories.ListAsync(1, null, false, Arg.Any<CancellationToken>()).Returns([]);

        await _service.ListAsync(1, new CategoryListQuery());

        _categories.Received(12).Add(Arg.Any<CategoryEntity>());
        _categories.Received(3).Add(Arg.Is<CategoryEntity>(c => c.Type == CategoryType.INCOME));
        _categories.Received(9).Add(Arg.Is<CategoryEntity>(c => c.Type == CategoryType.EXPENSE));
        await _categories.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task List_userWithCategories_doesNotSeed()
    {
        _categories.AnyAsync(1, Arg.Any<CancellationToken>()).Returns(true);
        _categories.ListAsync(1, null, false, Arg.Any<CancellationToken>()).Returns([Entity()]);

        var result = await _service.ListAsync(1, new CategoryListQuery());

        result.Should().ContainSingle();
        _categories.DidNotReceive().Add(Arg.Any<CategoryEntity>());
        await _categories.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task List_seedLosesTheRace_retriesAndReturnsTheOtherRequestsRows()
    {
        _categories.AnyAsync(1, Arg.Any<CancellationToken>()).Returns(false, false, true);
        _categories.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23505", "uk_categories_user_type_name"));
        _categories.ListAsync(1, null, false, Arg.Any<CancellationToken>()).Returns([Entity()]);

        var result = await _service.ListAsync(1, new CategoryListQuery());

        result.Should().ContainSingle();
        await _categories.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task List_seedFailsInsideAnOuterTransaction_doesNotRetry()
    {
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.InTransaction.Returns(true);
        unitOfWork.ExecuteAsync(Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Func<CancellationToken, Task>>()(CancellationToken.None));
        var service = new CategoryService(_categories, unitOfWork, _clock);
        _categories.AnyAsync(1, Arg.Any<CancellationToken>()).Returns(false);
        _categories.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23505", "uk_categories_user_type_name"));

        var act = () => service.ListAsync(1, new CategoryListQuery());

        await act.Should().ThrowAsync<CategoryNameTakenException>();
    }

    [Fact]
    public async Task List_ordersIncomeFirst_thenActiveBeforeArchived_thenTurkishName()
    {
        var archivedIncome = Entity("Arşiv", CategoryType.INCOME);
        archivedIncome.Archive(TestClock.Start);
        _categories.AnyAsync(1, Arg.Any<CancellationToken>()).Returns(true);
        _categories.ListAsync(1, null, true, Arg.Any<CancellationToken>()).Returns(
        [
            Entity("Zeytin"),
            Entity("Ilık"),
            Entity("İnci"),
            archivedIncome,
            Entity("Maaş", CategoryType.INCOME),
        ]);

        var result = await _service.ListAsync(1, new CategoryListQuery(null, true));

        result.Select(c => c.Name).Should().Equal("Maaş", "Arşiv", "Ilık", "İnci", "Zeytin");
    }

    [Fact]
    public void DefaultCategories_hasTheTwelveSpecifiedEntries()
    {
        DefaultCategories.All.Should().HaveCount(12);
        DefaultCategories.All.Select(c => (c.Type, c.Name)).Should().OnlyHaveUniqueItems();
        DefaultCategories.All.Should().OnlyContain(c => CategoryIcons.All.Contains(c.Icon));
        DefaultCategories.All.Select(c => c.Color).Should().OnlyContain(c => c.StartsWith('#') && c.Length == 7);
    }
}
