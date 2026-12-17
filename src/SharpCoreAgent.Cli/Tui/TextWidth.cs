using System.Globalization;
using System.Text;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// Measures and wraps text in terminal cells rather than in characters.
/// </summary>
/// <remarks>
/// A cell is not a char: a CJK ideograph occupies two, a combining accent occupies none, and an emoji is two
/// in every terminal this product supports. Getting this wrong is not cosmetic — a diff or a table that is
/// one cell too wide wraps the whole line and the layout below it shifts.
/// <para>
/// The width table is an approximation of Unicode East Asian Width with combining and control characters at
/// zero, which is what the terminals in the compatibility matrix agree on. It is data in this file, tested
/// against a table of representatives, rather than a dependency on a Unicode library.
/// </para>
/// </remarks>
public static class TextWidth
{
    /// <summary>Gets the column a tab advances to, used when a caller does not pass one.</summary>
    public const int DefaultTabWidth = 4;

    /// <summary>
    /// Measures one line, in cells.
    /// </summary>
    /// <param name="text">The text to measure; a newline is measured as zero because callers pass lines.</param>
    /// <param name="tabWidth">The tab stop; <see cref="DefaultTabWidth"/> when omitted.</param>
    /// <returns>The number of cells the line occupies.</returns>
    public static int Measure(ReadOnlySpan<char> text, int tabWidth = DefaultTabWidth)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(tabWidth, 1);

        var width = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            width += rune.Value == '\t'
                ? tabWidth - (width % tabWidth)
                : RuneWidth(rune);
        }

        return width;
    }

    /// <summary>
    /// Gets how many cells one rune occupies.
    /// </summary>
    /// <param name="rune">The rune.</param>
    /// <returns>0 for a control, a combining mark or a zero-width joiner; 2 for a wide or emoji rune; otherwise 1.</returns>
    public static int RuneWidth(Rune rune)
    {
        var value = rune.Value;

        if (value is < 0x20 or 0x7F || value is >= 0x80 and <= 0x9F)
        {
            return 0;
        }

        if (value is '\u200B' or '\u200C' or '\u200D' or '\uFEFF' or '\u00AD')
        {
            return 0;
        }

        var category = Rune.GetUnicodeCategory(rune);
        if (category is UnicodeCategory.NonSpacingMark
            or UnicodeCategory.EnclosingMark
            or UnicodeCategory.Format
            or UnicodeCategory.Control)
        {
            return 0;
        }

        return IsWide(value) ? 2 : 1;
    }

    /// <summary>
    /// Truncates a line to a number of cells, ending it with an ellipsis when it did not fit.
    /// </summary>
    /// <param name="text">The line.</param>
    /// <param name="maxCells">The widest the result may be, ellipsis included.</param>
    /// <param name="ellipsis">The marker appended when content is dropped; <c>…</c> by default.</param>
    /// <returns>The line, or a prefix of it that fits.</returns>
    public static string Truncate(string text, int maxCells, string ellipsis = "…")
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxCells, 0);
        ArgumentNullException.ThrowIfNull(ellipsis);

        if (Measure(text) <= maxCells)
        {
            return text;
        }

        var ellipsisWidth = Measure(ellipsis);
        if (ellipsisWidth >= maxCells)
        {
            return ellipsis;
        }

        var builder = new StringBuilder();
        var width = 0;
        var limit = maxCells - ellipsisWidth;
        Span<char> buffer = stackalloc char[2];
        foreach (var rune in text.EnumerateRunes())
        {
            var runeWidth = RuneWidth(rune);
            if (width + runeWidth > limit)
            {
                break;
            }

            var written = rune.EncodeToUtf16(buffer);
            builder.Append(buffer[..written]);
            width += runeWidth;
        }

        return builder.Append(ellipsis).ToString();
    }

    /// <summary>
    /// Wraps text to a width, preserving paragraphs and breaking a word that is wider than the line.
    /// </summary>
    /// <param name="text">The text; newlines start a new paragraph.</param>
    /// <param name="width">The widest a line may be, in cells.</param>
    /// <returns>One entry per rendered line, including empty ones for blank paragraphs.</returns>
    public static IReadOnlyList<string> Wrap(string text, int width)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);

        var lines = new List<string>();
        foreach (var paragraph in text.Split('\n'))
        {
            WrapLine(paragraph.TrimEnd('\r'), width, lines);
        }

        return lines;
    }

    private static void WrapLine(string line, int width, List<string> lines)
    {
        if (line.Length == 0)
        {
            lines.Add(string.Empty);
            return;
        }

        var current = new StringBuilder();
        var currentWidth = 0;
        var index = 0;
        Span<char> buffer = stackalloc char[2];
        while (index < line.Length)
        {
            var spacesStart = index;
            while (index < line.Length && line[index] == ' ')
            {
                index++;
            }

            var spaces = index - spacesStart;
            var wordStart = index;
            while (index < line.Length && line[index] != ' ')
            {
                index++;
            }

            var word = line.AsSpan(wordStart, index - wordStart);
            var wordWidth = Measure(word);

            if (currentWidth > 0 && currentWidth + spaces + wordWidth > width)
            {
                lines.Add(current.ToString());
                current.Clear();
                currentWidth = 0;
                spaces = 0;
            }

            if (spaces > 0 && currentWidth > 0)
            {
                current.Append(' ', spaces);
                currentWidth += spaces;
            }

            if (wordWidth <= width)
            {
                current.Append(word);
                currentWidth += wordWidth;
                continue;
            }

            foreach (var rune in word.EnumerateRunes())
            {
                var runeWidth = RuneWidth(rune);
                if (currentWidth + runeWidth > width && currentWidth > 0)
                {
                    lines.Add(current.ToString());
                    current.Clear();
                    currentWidth = 0;
                }

                var written = rune.EncodeToUtf16(buffer);
                current.Append(buffer[..written]);
                currentWidth += runeWidth;
            }
        }

        if (current.Length > 0 || lines.Count == 0)
        {
            lines.Add(current.ToString());
        }
    }

    private static bool IsWide(int value) => value switch
    {
        >= 0x1100 and <= 0x115F => true,
        >= 0x2E80 and <= 0x303E => true,
        >= 0x3041 and <= 0x33FF => true,
        >= 0x3400 and <= 0x4DBF => true,
        >= 0x4E00 and <= 0x9FFF => true,
        >= 0xA000 and <= 0xA4CF => true,
        >= 0xAC00 and <= 0xD7A3 => true,
        >= 0xF900 and <= 0xFAFF => true,
        >= 0xFE10 and <= 0xFE19 => true,
        >= 0xFE30 and <= 0xFE6F => true,
        >= 0xFF00 and <= 0xFF60 => true,
        >= 0xFFE0 and <= 0xFFE6 => true,
        >= 0x1F300 and <= 0x1F64F => true,
        >= 0x1F900 and <= 0x1F9FF => true,
        >= 0x1FA70 and <= 0x1FAFF => true,
        >= 0x20000 and <= 0x3FFFD => true,
        _ => false,
    };
}

