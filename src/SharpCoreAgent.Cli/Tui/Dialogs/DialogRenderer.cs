using System.Text;

namespace SharpCoreAgent.Cli.Tui.Dialogs;

/// <summary>
/// Where a dialog sits on a screen.
/// </summary>
/// <param name="X">The left column.</param>
/// <param name="Y">The top row.</param>
/// <param name="Width">The columns the panel owns.</param>
/// <param name="Height">The rows the panel owns.</param>
public readonly record struct DialogRect(int X, int Y, int Width, int Height)
{
    /// <summary>Gets the first column past the panel.</summary>
    public int Right => X + Width;

    /// <summary>Gets the first row past the panel.</summary>
    public int Bottom => Y + Height;

    /// <summary>Answers whether a cell belongs to the panel.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>Whether the cell is inside.</returns>
    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;
}

/// <summary>
/// Paints a dialog: the dimmed backdrop, the panel, the title, the body and the hints.
/// </summary>
/// <remarks>
/// <para>
/// Two rules are enforced here rather than asked for. <b>Nothing is painted outside the panel's rectangle</b>:
/// every write goes through one clip, so a body line longer than the panel is cut by the renderer instead of
/// spilling into the transcript behind it. And <b>the backdrop is dimmed, not cleared</b>: the cells under the
/// panel keep their glyphs with their colours pulled toward the background, which is what makes a modal read as
/// a layer above the session rather than a different screen.
/// </para>
/// <para>
/// The border follows <see cref="Glyphs.IsAscii"/>: a terminal that cannot render <c>│</c> gets <c>|</c>, the
/// same rule the transcript already follows.
/// </para>
/// </remarks>
public sealed class DialogRenderer
{
    /// <summary>How far the backdrop's colours are pulled toward the background.</summary>
    public const double BackdropDim = 0.55;

    private readonly Theme _theme;
    private readonly Glyphs _glyphs;

    /// <summary>
    /// Creates a renderer.
    /// </summary>
    /// <param name="theme">The palette.</param>
    /// <param name="glyphs">The glyph set, or null for the Unicode one.</param>
    public DialogRenderer(Theme theme, Glyphs? glyphs = null)
    {
        ArgumentNullException.ThrowIfNull(theme);
        _theme = theme;
        _glyphs = glyphs ?? Glyphs.Unicode;
    }

    /// <summary>
    /// Computes the rectangle a dialog occupies on a screen.
    /// </summary>
    /// <param name="dialog">The dialog, whose body decides the height.</param>
    /// <param name="screenWidth">The screen's columns.</param>
    /// <param name="screenHeight">The screen's rows.</param>
    /// <returns>The panel's rectangle, always at least 24×6 and never larger than the screen.</returns>
    public static DialogRect Measure(Dialog dialog, int screenWidth, int screenHeight)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        ArgumentOutOfRangeException.ThrowIfLessThan(screenWidth, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(screenHeight, 1);

        var width = Math.Clamp((int)(screenWidth * 0.66), 44, 92);
        width = Math.Min(width, screenWidth - 2);
        width = Math.Max(width, Math.Min(24, screenWidth));

        var body = dialog.Body(Math.Max(1, width - 4)).Count;
        var height = Math.Min(body + 4, screenHeight - 2);
        height = Math.Max(height, Math.Min(6, screenHeight));

        return new DialogRect(
            Math.Max(0, (screenWidth - width) / 2),
            Math.Max(0, (screenHeight - height) / 2),
            width,
            height);
    }

    /// <summary>
    /// Paints a dialog onto a screen.
    /// </summary>
    /// <param name="screen">The screen; its previous content becomes the dimmed backdrop.</param>
    /// <param name="dialog">The dialog to paint.</param>
    public void Render(Screen screen, Dialog dialog)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(dialog);

        var rect = Measure(dialog, screen.Width, screen.Height);
        Dim(screen, rect);
        Fill(screen, rect);
        Border(screen, rect, dialog.Title);
        Body(screen, rect, dialog);
        Hints(screen, rect, dialog);
    }

    private static Rgb Dim(Rgb color, Rgb background, double factor)
    {
        static byte Blend(byte value, byte toward, double amount) =>
            (byte)Math.Round(value + ((toward - value) * amount), MidpointRounding.AwayFromZero);

        return new Rgb(
            Blend(color.R, background.R, factor),
            Blend(color.G, background.G, factor),
            Blend(color.B, background.B, factor));
    }

    private void Dim(Screen screen, DialogRect rect)
    {
        var background = _theme.Background ?? Rgb.Black;
        for (var y = 0; y < screen.Height; y++)
        {
            for (var x = 0; x < screen.Width; x++)
            {
                if (rect.Contains(x, y))
                {
                    continue;
                }

                var cell = screen[x, y];
                if (cell.IsContinuation)
                {
                    // A wide rune owns its second cell; repainting it alone would leave half a glyph behind.
                    continue;
                }

                var foreground = Dim(cell.Foreground, background, BackdropDim);
                var cellBackground = cell.Background is { } existing
                    ? Dim(existing, background, BackdropDim)
                    : background;
                screen.Set(x, y, cell.Glyph, foreground, cellBackground, cell.Style | CellStyle.Dim);
            }
        }
    }

    private void Fill(Screen screen, DialogRect rect)
    {
        for (var y = rect.Y; y < rect.Bottom; y++)
        {
            for (var x = rect.X; x < rect.Right; x++)
            {
                screen.Set(x, y, new Rune(' '), _theme.Text, _theme.Raised);
            }
        }
    }

    private void Border(Screen screen, DialogRect rect, string title)
    {
        var (topLeft, topRight, bottomLeft, bottomRight, horizontal, vertical) = _glyphs.IsAscii
            ? ('+', '+', '+', '+', '-', '|')
            : ('┌', '┐', '└', '┘', '─', '│');

        for (var x = rect.X + 1; x < rect.Right - 1; x++)
        {
            Put(screen, rect, x, rect.Y, horizontal, _theme.Accents.Muted);
            Put(screen, rect, x, rect.Bottom - 1, horizontal, _theme.Accents.Muted);
        }

        for (var y = rect.Y + 1; y < rect.Bottom - 1; y++)
        {
            Put(screen, rect, rect.X, y, vertical, _theme.Accents.Muted);
            Put(screen, rect, rect.Right - 1, y, vertical, _theme.Accents.Muted);
        }

        Put(screen, rect, rect.X, rect.Y, topLeft, _theme.Accents.Muted);
        Put(screen, rect, rect.Right - 1, rect.Y, topRight, _theme.Accents.Muted);
        Put(screen, rect, rect.X, rect.Bottom - 1, bottomLeft, _theme.Accents.Muted);
        Put(screen, rect, rect.Right - 1, rect.Bottom - 1, bottomRight, _theme.Accents.Muted);

        // The title sits in the top border, so it never costs a body row: a panel that needs every line for the
        // question should not spend one on its own name.
        var text = TextWidth.Truncate($" {title} ", Math.Max(0, rect.Width - 4));
        Write(screen, rect, rect.X + 2, rect.Y, text, _theme.Accents.Act, CellStyle.Bold);
    }

    private void Body(Screen screen, DialogRect rect, Dialog dialog)
    {
        var width = Math.Max(1, rect.Width - 4);
        var lines = dialog.Body(width);
        var first = rect.Y + 1;
        var last = Math.Max(first, rect.Bottom - 2);

        for (var index = 0; index < lines.Count && first + index < last; index++)
        {
            var line = lines[index];
            var (color, style) = Paint(line.Emphasis);
            Write(screen, rect, rect.X + 2, first + index, TextWidth.Truncate(line.Text, width), color, style);
        }
    }

    private void Hints(Screen screen, DialogRect rect, Dialog dialog)
    {
        if (dialog.Hints.Count == 0)
        {
            return;
        }

        var text = string.Join("  ·  ", dialog.Hints);
        Write(
            screen,
            rect,
            rect.X + 2,
            rect.Bottom - 2,
            TextWidth.Truncate(text, Math.Max(1, rect.Width - 4)),
            _theme.Accents.Muted,
            CellStyle.None);
    }

    private (Rgb Color, CellStyle Style) Paint(DialogEmphasis emphasis) => emphasis switch
    {
        DialogEmphasis.Strong => (_theme.Text, CellStyle.Bold),
        DialogEmphasis.Muted => (_theme.Accents.Muted, CellStyle.None),
        DialogEmphasis.Accent => (_theme.Accents.Act, CellStyle.Bold),
        DialogEmphasis.Success => (_theme.Accents.Success, CellStyle.None),
        DialogEmphasis.Error => (_theme.Accents.Error, CellStyle.None),
        _ => (_theme.Text, CellStyle.None),
    };

    private void Write(Screen screen, DialogRect rect, int x, int y, string text, Rgb color, CellStyle style)
    {
        var column = x;
        foreach (var rune in text.EnumerateRunes())
        {
            if (column >= rect.Right - 1)
            {
                // The clip: a glyph that would touch the border stops here rather than covering it.
                return;
            }

            var width = Put(screen, rect, column, y, rune, color, style);
            if (width > 0)
            {
                column += width;
            }
        }
    }

    private int Put(Screen screen, DialogRect rect, int x, int y, Rune glyph, Rgb color, CellStyle style = CellStyle.None)
    {
        if (!rect.Contains(x, y))
        {
            return 0;
        }

        return screen.Set(x, y, glyph, color, _theme.Raised, style);
    }

    private void Put(Screen screen, DialogRect rect, int x, int y, char glyph, Rgb color) =>
        Put(screen, rect, x, y, new Rune(glyph), color);
}
