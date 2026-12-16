using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace FinSight.UnitTests.Finance.Import.Statements;

/// <summary>Writes a PDF with an ordinary font, like most banks' statements.</summary>
internal static class StandardStatementPdf
{
    public static byte[] Build(params (double X, double Y, string Text)[] texts)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        foreach (var (x, y, text) in texts)
        {
            page.AddText(text, 8, new UglyToad.PdfPig.Core.PdfPoint(x, y), font);
        }
        return builder.Build();
    }
}
