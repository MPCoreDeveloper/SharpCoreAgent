using System.Text;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// Glyph attributes a cell can carry, as a bit set so a pen is one comparison.
/// </summary>
[Flags]
public enum CellStyle
{
    /// <summary>No attribute.</summary>
    None = 0,

    /// <summary>Bold, used for names and headings.</summary>
    Bold = 1,

    /// <summary>Dim, used for timings and reasoning.</summary>
    Dim = 2,

    /// <summary>Italic, used for quoted text.</summary>
    Italic = 4,

    /// <summary>Underlined, used for links.</summary>
    Underline = 8,
}

/// <summary>
/// One character cell: a glyph, its pen, and whether it is the continuation of a wide glyph.
/// </summary>
/// <param name="Glyph">The glyph; <c>\0</c> when this cell is the second half of a wide rune.</param>
/// <param name="Foreground">The text colour.</param>
/// <param name="Background">The background colour, or null to keep the terminal's own.</param>
/// <param name="Style">The attributes.</param>
public readonly record struct ScreenCell(Rune Glyph, Rgb Foreground, Rgb? Background, CellStyle Style)
{
    /// <summary>Gets a value indicating whether this cell is the trailing half of a wide glyph.</summary>
    public bool IsContinuation => Glyph.Value == 0;
}

/// <summary>
/// A frame buffer: cells in, the smallest escape sequence that turns the previous frame into this one out.
/// </summary>
/// <remarks>
/// <para>
/// A terminal is a grid of cells, so painting is a diff problem: a frame that changed one character should
/// send one character, not a screen. <see cref="Frame"/> compares the back buffer with the last presented
/// front buffer and emits a cursor move only where the pen jumped and an SGR only where the pen changed.
/// </para>
/// <para>
/// The buffer is not thread-safe on purpose: one renderer thread owns it, and the presenter that feeds it is
/// the type that locks.
/// </para>
/// </remarks>
public sealed class Screen
{
    private ScreenCell[] _front;
    private ScreenCell[] _back;
    private int _width;
    private int _height;
    private readonly ColorDepth _depth;

    /// <summary>
    /// Creates a screen of a size, filled with blanks in the default pen.
    /// </summary>
    /// <param name="width">The number of columns.</param>
    /// <param name="height">The number of rows.</param>
    /// <param name="foreground">The pen blank cells use.</param>
    /// <param name="background">The background, or null to keep the terminal's own.</param>
    /// <param name="depth">The terminal's colour capability; 24-bit when omitted.</param>
    public Screen(
        int width,
        int height,
        Rgb foreground,
        Rgb? background = null,
        ColorDepth depth = ColorDepth.TrueColor)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        _width = width;
        _height = height;
        _depth = depth;
        _back = NewBuffer(width, height, foreground, background);
        _front = (ScreenCell[])_back.Clone();
    }

    /// <summary>Gets the number of columns.</summary>
    public int Width => _width;

    /// <summary>Gets the number of rows.</summary>
    public int Height => _height;

    /// <summary>
    /// Gets the cell at a position, for a test that wants to assert what the frame will say.
    /// </summary>
    /// <param name="x">The column, zero-based.</param>
    /// <param name="y">The row, zero-based.</param>
    /// <returns>The cell.</returns>
    public ScreenCell this[int x, int y] => _back[(y * _width) + x];

    /// <summary>
    /// Changes the size, discarding both buffers so the next frame repaints everything.
    /// </summary>
    /// <param name="width">The new column count.</param>
    /// <param name="height">The new row count.</param>
    /// <param name="foreground">The pen blank cells use.</param>
    /// <param name="background">The background, or null.</param>
    public void Resize(int width, int height, Rgb foreground, Rgb? background = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        _width = width;
        _height = height;
        _back = NewBuffer(width, height, foreground, background);

        // The terminal may still show the old frame, so the front buffer is filled with a marker glyph that no
        // real cell carries: the next Frame repaints every cell instead of assuming the screen is already blank.
        _front = new ScreenCell[width * height];
        Array.Fill(_front, new ScreenCell(new Rune('\u0001'), foreground, background, CellStyle.None));
    }

    /// <summary>
    /// Fills every cell with a blank in a pen.
    /// </summary>
    /// <param name="foreground">The pen for the blanks.</param>
    /// <param name="background">The background, or null.</param>
    public void Clear(Rgb foreground, Rgb? background = null) =>
        _back = NewBuffer(_width, _height, foreground, background);

    /// <summary>
    /// Writes one glyph, refusing to split a wide glyph at the right edge.
    /// </summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="glyph">The glyph.</param>
    /// <param name="foreground">The text colour.</param>
    /// <param name="background">The background, or null.</param>
    /// <param name="style">The attributes.</param>
    /// <returns>The number of cells the glyph occupies, or 0 when it did not fit.</returns>
    public int Set(int x, int y, Rune glyph, Rgb foreground, Rgb? background = null, CellStyle style = CellStyle.None)
    {
        if (y < 0 || y >= _height || x < 0 || x >= _width)
        {
            return 0;
        }

        var width = TextWidth.RuneWidth(glyph);
        if (width == 0)
        {
            return 0;
        }

        var index = (y * _width) + x;
        if (width == 2 && x == _width - 1)
        {
            // A wide glyph cannot straddle the edge: draw a blank rather than one half of a character.
            _back[index] = new ScreenCell(new Rune(' '), foreground, background, style);
            return 1;
        }

        _back[index] = new ScreenCell(glyph, foreground, background, style);
        if (width == 2)
        {
            _back[index + 1] = new ScreenCell(new Rune('\0'), foreground, background, style);
        }

        return width;
    }

    /// <summary>
    /// Writes text from a position, clipping at the right edge.
    /// </summary>
    /// <param name="x">The starting column.</param>
    /// <param name="y">The row.</param>
    /// <param name="text">The text.</param>
    /// <param name="foreground">The text colour.</param>
    /// <param name="background">The background, or null.</param>
    /// <param name="style">The attributes.</param>
    /// <returns>The number of cells written.</returns>
    public int Write(
        int x,
        int y,
        ReadOnlySpan<char> text,
        Rgb foreground,
        Rgb? background = null,
        CellStyle style = CellStyle.None)
    {
        var written = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var width = Set(x + written, y, rune, foreground, background, style);
            if (width == 0)
            {
                if (x + written >= _width)
                {
                    break;
                }

                continue;
            }

            written += width;
            if (x + written >= _width)
            {
                break;
            }
        }

        return written;
    }


    /// <summary>
    /// Renders the cells that changed since the last frame as escape sequences.
    /// </summary>
    /// <returns>
    /// The smallest sequence that turns the previously presented frame into this one, or an empty string when
    /// nothing changed. It ends with a reset when it emitted anything, so a caller's next write starts from a
    /// known pen.
    /// </returns>
    public string Frame()
    {
        var builder = new StringBuilder();
        Pen? pen = null;
        var cursorX = -1;
        var cursorY = -1;
        Span<char> glyphBuffer = stackalloc char[2];

        for (var y = 0; y < _height; y++)
        {
            for (var x = 0; x < _width; x++)
            {
                var index = (y * _width) + x;
                var cell = _back[index];
                if (cell.Equals(_front[index]))
                {
                    continue;
                }

                _front[index] = cell;
                if (cell.IsContinuation)
                {
                    continue;
                }

                if (x != cursorX || y != cursorY)
                {
                    AppendCursor(builder, x, y);
                    cursorX = x;
                    cursorY = y;
                }

                var next = new Pen(cell.Foreground, cell.Background, cell.Style);
                if (pen is null || !next.Equals(pen.Value))
                {
                    AppendPen(builder, next, _depth);
                    pen = next;
                }

                builder.Append(glyphBuffer[..cell.Glyph.EncodeToUtf16(glyphBuffer)]);
                cursorX += TextWidth.RuneWidth(cell.Glyph);
            }
        }

        if (builder.Length > 0)
        {
            builder.Append("\u001b[0m");
        }

        return builder.ToString();
    }

    /// <summary>
    /// Gets the visible text of the back buffer, one entry per row, for a golden file or a test.
    /// </summary>
    /// <returns>The rows, trailing blanks removed.</returns>
    public IReadOnlyList<string> SnapshotText()
    {
        var lines = new string[_height];
        Span<char> glyphBuffer = stackalloc char[2];
        for (var y = 0; y < _height; y++)
        {
            var builder = new StringBuilder(_width);
            for (var x = 0; x < _width; x++)
            {
                var cell = _back[(y * _width) + x];
                if (!cell.IsContinuation)
                {
                    builder.Append(glyphBuffer[..cell.Glyph.EncodeToUtf16(glyphBuffer)]);
                }
            }

            lines[y] = builder.ToString().TrimEnd();
        }

        return lines;
    }


    private static ScreenCell[] NewBuffer(int width, int height, Rgb foreground, Rgb? background)
    {
        var cells = new ScreenCell[width * height];
        Array.Fill(cells, new ScreenCell(new Rune(' '), foreground, background, CellStyle.None));
        return cells;
    }

    private static void AppendCursor(StringBuilder builder, int x, int y) =>
        builder.Append("\u001b[").Append(y + 1).Append(';').Append(x + 1).Append('H');

    private static void AppendPen(StringBuilder builder, Pen pen, ColorDepth depth)
    {
        builder.Append("\u001b[0");
        if (pen.Style.HasFlag(CellStyle.Bold))
        {
            builder.Append(";1");
        }

        if (pen.Style.HasFlag(CellStyle.Dim))
        {
            builder.Append(";2");
        }

        if (pen.Style.HasFlag(CellStyle.Italic))
        {
            builder.Append(";3");
        }

        if (pen.Style.HasFlag(CellStyle.Underline))
        {
            builder.Append(";4");
        }

        builder.Append(';').Append(ColorQuantizer.Foreground(pen.Foreground, depth));
        if (pen.Background is { } background)
        {
            builder.Append(';').Append(ColorQuantizer.Background(background, depth));
        }

        builder.Append('m');
    }

    private readonly record struct Pen(Rgb Foreground, Rgb? Background, CellStyle Style);
}

