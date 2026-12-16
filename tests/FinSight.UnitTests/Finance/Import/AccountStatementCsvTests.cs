using System.Text;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Services.Import;

namespace FinSight.UnitTests.Finance.Import;

/// <summary>A bank's "Hesap hareketleri" export: signed amounts with a TL suffix, a running balance, the description last.</summary>
public class AccountStatementCsvTests
{
    [Theory]
    [InlineData("Tarih;Tutar;Bakiye;Açıklama\n16.12.2026;-1.624,65 TL;18.087,02 TL;Balkan Yerleşkesi\n14.12.2026;25.000,00 TL;43.087,02 TL;Maaş Ödemesi\n")]
    [InlineData("Tarih,Tutar,Bakiye,Açıklama\n16.12.2026,\"-1.624,65 TL\",\"18.087,02 TL\",Balkan Yerleşkesi\n14.12.2026,\"25.000,00 TL\",\"43.087,02 TL\",Maaş Ödemesi\n")]
    public void Read_hesapHareketleriExport_usesTutarAndIgnoresBakiye(string csv)
    {
        var file = ImportFileReader.Read(Encoding.UTF8.GetBytes(csv));
        var rows = file.Rows.Select(r => ImportRowParser.Parse(r, file.Columns, new DateOnly(2026, 12, 16))).ToList();

        rows.Select(r => (r.OccurredOn, r.Amount, r.Type, r.Description)).Should().Equal(
            (new DateOnly(2026, 12, 16), 1624.65m, CategoryType.EXPENSE, "Balkan Yerleşkesi"),
            (new DateOnly(2026, 12, 14), 25000.00m, CategoryType.INCOME, "Maaş Ödemesi"));
        rows.Should().OnlyContain(r => r.Errors.Count == 0);
    }
}
