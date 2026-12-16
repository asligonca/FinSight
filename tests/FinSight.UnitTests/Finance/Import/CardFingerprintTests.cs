using System.Security.Cryptography;
using System.Text;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Services.Import;

namespace FinSight.UnitTests.Finance.Import;

public class CardFingerprintTests
{
    private static readonly DateOnly Day = new(2026, 12, 1);

    private static string Sha(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void WithoutCard_matchesTheOriginalFormula()
    {
        ImportValues.Fingerprint(Day, CategoryType.EXPENSE, 45m, " Migros ", 1)
            .Should().Be(Sha("2026-12-01|EXPENSE|45.00|migros|1"));
        ImportValues.Fingerprint(Day, CategoryType.EXPENSE, 45m, "Migros", 1, cardId: null)
            .Should().Be(Sha("2026-12-01|EXPENSE|45.00|migros|1"));
    }

    [Fact]
    public void WithCard_appendsTheCardId()
    {
        ImportValues.Fingerprint(Day, CategoryType.EXPENSE, 45m, "Migros", 1, cardId: 7)
            .Should().Be(Sha("2026-12-01|EXPENSE|45.00|migros|1|card:7"));
    }

    [Fact]
    public void SameRow_onDifferentCards_givesDifferentFingerprints()
    {
        var rows = new[] { (Day, CategoryType.EXPENSE, 45m, (string?)"Migros") };

        var none = ImportValues.Fingerprints(rows);
        var seven = ImportValues.Fingerprints(rows, 7);
        var eight = ImportValues.Fingerprints(rows, 8);

        new[] { none[0], seven[0], eight[0] }.Should().OnlyHaveUniqueItems();
        ImportValues.Fingerprints(rows, 7).Should().Equal(seven);
    }
}
