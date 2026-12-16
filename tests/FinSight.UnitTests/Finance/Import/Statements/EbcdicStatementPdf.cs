using System.Globalization;
using System.Text;

namespace FinSight.UnitTests.Finance.Import.Statements;

/// <summary>
/// Writes a small PDF the way Akbank's print driver does: Type 3 bitmap fonts without Unicode data,
/// text coded in EBCDIC, and the Turkish letters ı İ ş ğ drawn from a separate font whose codes mean nothing.
/// </summary>
internal sealed class EbcdicStatementPdf
{
    private const byte SupplementDotlessI = 0xA4;
    private const byte SupplementDottedI = 0xA5;
    private const byte SupplementSCedilla = 0xA6;
    private const byte SupplementGBreve = 0xA7;

    private static readonly Encoding Ebcdic = CodePagesEncodingProvider.Instance.GetEncoding(500)!;
    private readonly StringBuilder content = new();

    /// <summary>Writes text at a position. ı, İ, ş and ğ go through the supplement font; everything else is EBCDIC.</summary>
    public EbcdicStatementPdf Text(double x, double y, string text)
    {
        content.Append(CultureInfo.InvariantCulture, $"BT 1 0 0 1 {x:0.##} {y:0.##} Tm\n");
        var main = new StringBuilder();
        void FlushMain()
        {
            if (main.Length > 0)
            {
                content.Append("/F1 1 Tf <").Append(Convert.ToHexString(Ebcdic.GetBytes(main.ToString()))).Append("> Tj\n");
                main.Clear();
            }
        }
        foreach (var ch in text)
        {
            byte? special = ch switch
            {
                'ı' => SupplementDotlessI,
                'İ' => SupplementDottedI,
                'ş' or 'Ş' => SupplementSCedilla,
                'ğ' or 'Ğ' => SupplementGBreve,
                _ => null,
            };
            if (special is { } code)
            {
                FlushMain();
                content.Append(CultureInfo.InvariantCulture, $"/F2 1 Tf <{code:X2}> Tj\n");
            }
            else
            {
                main.Append(ch);
            }
        }
        FlushMain();
        content.Append("ET\n");
        return this;
    }

    public byte[] Build()
    {
        var mainCodes = Enumerable.Range(0x40, 0xFF - 0x40 + 1).ToList();
        var supplement = new Dictionary<byte, string[]>
        {
            [SupplementDotlessI] = Rows("##", 10),
            [SupplementDottedI] = [.. Rows("##", 2), .. Rows("..", 2), .. Rows("##", 10)],
            [SupplementSCedilla] = [.. Rows("######", 8), .. Rows("......", 1), .. Rows("..##..", 2)],
            [SupplementGBreve] = [.. Rows(".####.", 1), .. Rows("......", 1), .. Rows("######", 8)],
        };

        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 5 0 R /F2 6 0 R >> >> /Contents 4 0 R >>",
            Stream(content.ToString()),
        };
        var font1 = objects.Count + 1;
        var font2 = font1 + 1;
        var nextObject = font2 + 1;

        var procs1 = new StringBuilder();
        var procObjects = new List<string>();
        foreach (var code in mainCodes)
        {
            procs1.Append(CultureInfo.InvariantCulture, $"/C{code:x} {nextObject++} 0 R ");
            procObjects.Add(Stream("5 0 0 0 5 8 d1"));
        }
        var procs2 = new StringBuilder();
        foreach (var (code, rows) in supplement)
        {
            procs2.Append(CultureInfo.InvariantCulture, $"/C{code:x} {nextObject++} 0 R ");
            procObjects.Add(Stream(Bitmap(rows)));
        }

        objects.Add(Type3Font(mainCodes, procs1.ToString()));
        objects.Add(Type3Font(supplement.Keys.Select(c => (int)c).ToList(), procs2.ToString()));
        objects.AddRange(procObjects);
        return Write(objects);
    }

    private static string[] Rows(string row, int count) => Enumerable.Repeat(row, count).ToArray();

    private static string Type3Font(List<int> codes, string charProcs)
    {
        var first = codes.Min();
        var last = codes.Max();
        var widths = string.Join(' ', Enumerable.Range(first, last - first + 1).Select(_ => "5"));
        var differences = string.Join(' ', codes.Select(c => string.Create(CultureInfo.InvariantCulture, $"{c} /C{c:x}")));
        return $"<< /Type /Font /Subtype /Type3 /FontBBox [0 0 5 8] /FontMatrix [1 0 0 1 0 0] /FirstChar {first} /LastChar {last} "
            + $"/Widths [{widths}] /Encoding << /Type /Encoding /Differences [{differences}] >> /CharProcs << {charProcs}>> /Resources << >> >>";
    }

    /// <summary>A glyph drawn as a 1-bit image mask, as the bank's driver does.</summary>
    private static string Bitmap(string[] rows)
    {
        var width = rows[0].Length;
        var bytes = new List<byte>();
        foreach (var row in rows)
        {
            for (var x = 0; x < width; x += 8)
            {
                byte b = 0;
                for (var bit = 0; bit < 8 && x + bit < width; bit++)
                {
                    if (row[x + bit] == '#')
                    {
                        b |= (byte)(0x80 >> bit);
                    }
                }
                bytes.Add(b);
            }
        }
        return string.Create(CultureInfo.InvariantCulture, $"5 0 0 0 5 8 d1 q {width} 0 0 {rows.Length} 0 0 cm BI /W {width} /H {rows.Length} /BPC 1 /IM true /D [1 0] ID ")
            + Encoding.Latin1.GetString(bytes.ToArray()) + "\nEI Q";
    }

    private static string Stream(string data)
        => $"<< /Length {Encoding.Latin1.GetByteCount(data)} >>\nstream\n{data}\nendstream";

    private static byte[] Write(List<string> objects)
    {
        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(Encoding.Latin1.GetByteCount(pdf.ToString()));
            pdf.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = Encoding.Latin1.GetByteCount(pdf.ToString());
        pdf.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            pdf.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }
        pdf.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }
}
