namespace FinSight.Modules.Finance.Services.Import.Statements;

/// <summary>
/// Some bank print drivers (Akbank's) draw the Turkish letters that EBCDIC has no code for (ı İ ş Ş ğ Ğ)
/// from a separate bitmap font whose codes change from file to file. Their shapes are easy to tell apart:
/// ı is a bar, İ a bar with a dot above, ğ a letter with a mark above, ş a letter with a mark below.
/// ş and ğ come back as placeholders because the bitmap alone can't tell upper from lower case.
/// </summary>
internal static class TurkishGlyphShapes
{
    internal const char SCedilla = '';
    internal const char GBreve = '';

    public static bool IsBlank(bool[,] ink) => !ink.Cast<bool>().Any(b => b);

    /// <param name="ink">Rows from top to bottom; true where the glyph is drawn.</param>
    public static char? Classify(bool[,] ink)
    {
        var height = ink.GetLength(0);
        var width = ink.GetLength(1);
        var blocks = new List<(int Top, int Bottom, int Left, int Right, int Pixels)>();
        (int Top, int Bottom, int Left, int Right, int Pixels)? current = null;
        for (var y = 0; y < height; y++)
        {
            var left = -1;
            var right = -1;
            var pixels = 0;
            for (var x = 0; x < width; x++)
            {
                if (!ink[y, x])
                {
                    continue;
                }
                left = left < 0 ? x : left;
                right = x;
                pixels++;
            }
            if (pixels == 0)
            {
                if (current is { } done)
                {
                    blocks.Add(done);
                    current = null;
                }
                continue;
            }
            current = current is { } c
                ? (c.Top, y, Math.Min(c.Left, left), Math.Max(c.Right, right), c.Pixels + pixels)
                : (y, y, left, right, pixels);
        }
        if (current is { } last)
        {
            blocks.Add(last);
        }
        if (blocks.Count == 0)
        {
            return null;
        }

        var main = blocks.MaxBy(b => b.Pixels);
        var bodyWidth = main.Right - main.Left + 1;
        var bodyHeight = main.Bottom - main.Top + 1;
        var narrow = bodyWidth * 2 <= bodyHeight;
        var markAbove = blocks.Any(b => b.Bottom < main.Top);
        var markBelow = blocks.Any(b => b.Top > main.Bottom);

        return (narrow, markAbove, markBelow) switch
        {
            (true, false, false) => 'ı',
            (true, true, false) => 'İ',
            (false, true, false) => GBreve,
            (false, false, true) => SCedilla,
            _ => null,
        };
    }

    /// <summary>Turns the ş/ğ placeholders into letters, upper case at the start of a word or inside an upper-case word.</summary>
    public static string ResolveCase(string text)
    {
        if (text.IndexOfAny([SCedilla, GBreve]) < 0)
        {
            return text;
        }
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] != SCedilla && chars[i] != GBreve)
            {
                continue;
            }
            var previous = i > 0 ? chars[i - 1] : ' ';
            var next = i + 1 < chars.Length ? chars[i + 1] : ' ';
            var upper = !char.IsLetter(previous)
                || (char.IsUpper(previous) && !(char.IsLetter(next) && char.IsLower(next)));
            chars[i] = (chars[i], upper) switch
            {
                (SCedilla, true) => 'Ş',
                (SCedilla, false) => 'ş',
                (_, true) => 'Ğ',
                _ => 'ğ',
            };
        }
        return new string(chars);
    }
}
