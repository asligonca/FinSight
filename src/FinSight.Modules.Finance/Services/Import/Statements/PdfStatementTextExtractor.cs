using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Filters;
using UglyToad.PdfPig.Graphics.Operations;
using UglyToad.PdfPig.Graphics.Operations.TextShowing;
using UglyToad.PdfPig.Graphics.Operations.TextState;
using UglyToad.PdfPig.Tokens;

namespace FinSight.Modules.Finance.Services.Import.Statements;

/// <summary>
/// Reads the printed text of a PDF with its positions and groups it into lines and cells.
/// Normal fonts are read as Unicode. Bitmap fonts without Unicode data, as Akbank's print driver writes them,
/// are read as EBCDIC (code page 500), with the Turkish letters told apart by their shape.
/// </summary>
internal static partial class PdfStatementTextExtractor
{
    private const double LineTolerance = 2.5;
    private const double WordGapRatio = 0.3;
    private const double CellGapRatio = 1.6;

    private static readonly Encoding Ebcdic = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(500)
        ?? throw new InvalidOperationException("EBCDIC code page 500 is not available");

    [GeneratedRegex(@"^C[0-9a-f]{1,2}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodeGlyphName();

    [GeneratedRegex(@"/W\s+(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex ImageWidth();

    [GeneratedRegex(@"/H\s+(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex ImageHeight();

    public static bool LooksLikePdf(ReadOnlySpan<byte> content) => content.StartsWith("%PDF-"u8);

    /// <returns>null when the file is not a readable PDF.</returns>
    public static StatementText? Extract(byte[] content)
    {
        try
        {
            using var document = PdfDocument.Open(content);
            var fonts = new FontReader(document);
            var pages = new List<StatementPage>();
            foreach (var page in document.GetPages())
            {
                pages.Add(new StatementPage(page.Number, Lines(Glyphs(page, fonts))));
            }
            return new StatementText(document.Information.Producer ?? string.Empty, pages);
        }
        catch (Exception e) when (e is PdfDocumentFormatException or InvalidOperationException or ArgumentException or IndexOutOfRangeException or InvalidCastException or KeyNotFoundException or NullReferenceException)
        {
            return null;
        }
    }

    private sealed record Glyph(double X, double Right, double Y, string Text);

    private static List<Glyph> Glyphs(Page page, FontReader fonts)
    {
        var letters = page.Letters;
        var codes = RawCodes(page);
        if (codes.Count != letters.Count)
        {
            codes = [];
        }
        var glyphs = new List<Glyph>(letters.Count);
        for (var i = 0; i < letters.Count; i++)
        {
            var letter = letters[i];
            var text = codes.Count > 0 && fonts.Decode(page, codes[i].Font, codes[i].Code) is { } decoded
                ? decoded
                : letter.Value;
            var x = letter.StartBaseLine.X;
            var right = Math.Max(letter.EndBaseLine.X, x + letter.Width);
            glyphs.Add(new Glyph(x, right, letter.StartBaseLine.Y, text));
        }
        return glyphs;
    }

    /// <summary>The font resource and byte code of every shown character, in the order PdfPig turns them into letters.</summary>
    private static List<(string Font, byte Code)> RawCodes(Page page)
    {
        var codes = new List<(string Font, byte Code)>();
        var font = string.Empty;
        void Add(IEnumerable<byte> bytes) => codes.AddRange(bytes.Select(b => (font, b)));
        foreach (var operation in page.Operations)
        {
            switch (operation)
            {
                case SetFontAndSize set:
                    font = set.Font.Data;
                    break;
                case ShowText show:
                    Add(show.Bytes.ToArray());
                    break;
                case MoveToNextLineShowText show:
                    Add(show.Bytes.ToArray());
                    break;
                case MoveToNextLineShowTextWithSpacing show:
                    Add(show.Bytes.ToArray());
                    break;
                case ShowTextsWithPositioning show:
                    foreach (var token in show.Array)
                    {
                        if (token is StringToken text)
                        {
                            Add(text.GetBytes());
                        }
                        else if (token is HexToken hex)
                        {
                            Add(hex.Bytes.ToArray());
                        }
                    }
                    break;
            }
        }
        return codes;
    }

    private static List<StatementLine> Lines(List<Glyph> glyphs)
    {
        var lines = new List<StatementLine>();
        var ordered = glyphs.Where(g => g.Text.Length > 0).OrderByDescending(g => g.Y).ToList();
        var start = 0;
        while (start < ordered.Count)
        {
            var top = ordered[start].Y;
            var end = start;
            while (end < ordered.Count && top - ordered[end].Y <= LineTolerance)
            {
                end++;
            }
            var cells = Cells(ordered.GetRange(start, end - start).OrderBy(g => g.X).ToList());
            if (cells.Count > 0)
            {
                lines.Add(new StatementLine(top, cells));
            }
            start = end;
        }
        return lines;
    }

    private static List<StatementCell> Cells(List<Glyph> line)
    {
        var printed = line.Where(g => !string.IsNullOrWhiteSpace(g.Text)).ToList();
        if (printed.Count == 0)
        {
            return [];
        }
        var widths = printed.Select(g => g.Right - g.X).Where(w => w > 0).Order().ToList();
        var charWidth = widths.Count > 0 ? widths[widths.Count / 2] : 4;

        var cells = new List<StatementCell>();
        var text = new StringBuilder();
        double left = printed[0].X, right = printed[0].X;
        foreach (var glyph in printed)
        {
            var gap = glyph.X - right;
            if (text.Length > 0 && gap > charWidth * CellGapRatio)
            {
                cells.Add(new StatementCell(left, right, Finish(text)));
                text.Clear();
                left = glyph.X;
            }
            else if (text.Length > 0 && gap > charWidth * WordGapRatio)
            {
                text.Append(' ');
            }
            text.Append(glyph.Text);
            right = Math.Max(right, glyph.Right);
        }
        cells.Add(new StatementCell(left, right, Finish(text)));
        return cells;
    }

    private static string Finish(StringBuilder text) => TurkishGlyphShapes.ResolveCase(text.ToString().Trim());

    /// <summary>Knows which fonts are EBCDIC bitmap fonts and decodes their codes.</summary>
    private sealed class FontReader(PdfDocument document)
    {
        private readonly Dictionary<(int Page, string Font, byte Code), string?> supplement = [];

        private enum FontKind { Unicode, Ebcdic, TurkishSupplement }

        private sealed record FontInfo(FontKind Kind, DictionaryToken? CharProcs);

        private readonly Dictionary<(int Page, string Font), FontInfo> infos = [];

        public string? Decode(Page page, string fontResource, byte code)
        {
            var info = Info(page, fontResource);
            switch (info.Kind)
            {
                case FontKind.Ebcdic:
                    return Ebcdic.GetString([code]);
                case FontKind.TurkishSupplement:
                    var key = (page.Number, fontResource, code);
                    if (!supplement.TryGetValue(key, out var letter))
                    {
                        var ink = Bitmap(info.CharProcs!, code);
                        letter = ink is null ? "?"
                            : TurkishGlyphShapes.IsBlank(ink) ? string.Empty
                            : TurkishGlyphShapes.Classify(ink)?.ToString() ?? "?";
                        supplement[key] = letter;
                    }
                    return letter;
                default:
                    return null;
            }
        }

        private FontInfo Info(Page page, string fontName)
        {
            if (infos.TryGetValue((page.Number, fontName), out var cached))
            {
                return cached;
            }
            var info = Inspect(page, fontName);
            infos[(page.Number, fontName)] = info;
            return info;
        }

        private FontInfo Inspect(Page page, string fontName)
        {
            if (Resolve(page.Dictionary.Data.GetValueOrDefault(NameToken.Resources.Data)) is not DictionaryToken resources
                || Resolve(resources.Data.GetValueOrDefault(NameToken.Font.Data)) is not DictionaryToken fonts)
            {
                return new FontInfo(FontKind.Unicode, null);
            }
            if (Resolve(fonts.Data.GetValueOrDefault(fontName)) is not DictionaryToken font
                || font.Data.GetValueOrDefault(NameToken.Subtype.Data) is not NameToken { Data: "Type3" }
                || font.Data.ContainsKey(NameToken.ToUnicode.Data)
                || Resolve(font.Data.GetValueOrDefault("CharProcs")) is not DictionaryToken charProcs
                || charProcs.Data.Count == 0
                || !charProcs.Data.Keys.All(k => CodeGlyphName().IsMatch(k)))
            {
                return new FontInfo(FontKind.Unicode, null);
            }
            var kind = charProcs.Data.ContainsKey("C40") ? FontKind.Ebcdic : FontKind.TurkishSupplement;
            return new FontInfo(kind, charProcs);
        }


        private IToken? Resolve(IToken? token)
            => token is IndirectReferenceToken reference ? document.Structure.GetObject(reference.Data).Data : token;

        private bool[,]? Bitmap(DictionaryToken charProcs, byte code)
        {
            var name = "C" + code.ToString("x", CultureInfo.InvariantCulture);
            if (Resolve(charProcs.Data.GetValueOrDefault(name)) is not StreamToken stream)
            {
                return null;
            }
            var data = stream.Decode(DefaultFilterProvider.Instance).ToArray();
            var text = Encoding.Latin1.GetString(data);
            var begin = text.IndexOf("BI", StringComparison.Ordinal);
            var id = text.IndexOf("ID", begin + 2, StringComparison.Ordinal);
            if (begin < 0 || id < 0)
            {
                return null;
            }
            var header = text[begin..id];
            if (header.Contains("/F", StringComparison.Ordinal) || !header.Contains("/BPC 1", StringComparison.Ordinal))
            {
                return null;
            }
            var width = int.Parse(ImageWidth().Match(header).Groups[1].Value, CultureInfo.InvariantCulture);
            var height = int.Parse(ImageHeight().Match(header).Groups[1].Value, CultureInfo.InvariantCulture);
            var offset = id + 3;
            var rowBytes = (width + 7) / 8;
            if (width <= 0 || height <= 0 || offset + rowBytes * height > data.Length)
            {
                return null;
            }
            var ink = new bool[height, width];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    ink[y, x] = (data[offset + y * rowBytes + x / 8] & (0x80 >> (x % 8))) != 0;
                }
            }
            return ink;
        }
    }
}
