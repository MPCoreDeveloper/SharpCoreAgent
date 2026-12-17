namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// A rectangle of cells, zero-based, as a layout hands it to a region.
/// </summary>
/// <param name="X">The left column.</param>
/// <param name="Y">The top row.</param>
/// <param name="Width">The number of columns.</param>
/// <param name="Height">The number of rows.</param>
public readonly record struct Rect(int X, int Y, int Width, int Height)
{
    /// <summary>Gets a rectangle with no cells.</summary>
    public static Rect Empty { get; } = new(0, 0, 0, 0);

    /// <summary>Gets a value indicating whether the rectangle has no cells to paint.</summary>
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>Gets the column just past the right edge.</summary>
    public int Right => X + Width;

    /// <summary>Gets the row just past the bottom edge.</summary>
    public int Bottom => Y + Height;
}

/// <summary>
/// The five regions a session is drawn in.
/// </summary>
/// <param name="Header">The one-row banner: workspace, model, mode, budget.</param>
/// <param name="Transcript">The scrollable conversation.</param>
/// <param name="Composer">The input block, one to seven rows.</param>
/// <param name="Status">The model/context/git/mode rows.</param>
/// <param name="Hints">The one-row key hints.</param>
public readonly record struct TuiLayout(Rect Header, Rect Transcript, Rect Composer, Rect Status, Rect Hints)
{
    /// <summary>
    /// Divides a terminal into the five regions, dropping the optional ones as the window shrinks.
    /// </summary>
    /// <param name="width">The terminal width.</param>
    /// <param name="height">The terminal height.</param>
    /// <param name="composerRows">How many rows the composer currently needs; clamped to 1–7.</param>
    /// <returns>The layout; a region that does not fit is <see cref="Rect.Empty"/>.</returns>
    /// <remarks>
    /// The transcript is the region that gives: it is the only one whose content can scroll, so the header,
    /// the composer and the status bar keep their rows down to a very small window. Below eight rows the hints
    /// go first, then the status bar, because a key hint is the one thing a developer can live without.
    /// </remarks>
    public static TuiLayout Compute(int width, int height, int composerRows = 1)
    {
        if (width <= 0 || height <= 0)
        {
            return new TuiLayout(Rect.Empty, Rect.Empty, Rect.Empty, Rect.Empty, Rect.Empty);
        }

        var composerHeight = Math.Clamp(composerRows, 1, Math.Min(7, height));
        var hintsHeight = height >= 8 ? 1 : 0;
        var statusHeight = 0;
        if (height >= 12)
        {
            statusHeight = 2;
        }
        else if (height >= 4)
        {
            statusHeight = 1;
        }

        var headerHeight = height >= 2 ? 1 : 0;

        var used = composerHeight + hintsHeight + statusHeight + headerHeight;
        if (used >= height)
        {
            // Extreme shrink: keep the composer, give it the window, and drop everything else.
            return new TuiLayout(
                Rect.Empty,
                Rect.Empty,
                new Rect(0, 0, width, height),
                Rect.Empty,
                Rect.Empty);
        }

        var transcriptHeight = height - used;
        var header = headerHeight == 1 ? new Rect(0, 0, width, 1) : Rect.Empty;
        var transcript = new Rect(0, headerHeight, width, transcriptHeight);
        var composer = new Rect(0, headerHeight + transcriptHeight, width, composerHeight);
        var status = statusHeight > 0
            ? new Rect(0, composer.Bottom, width, statusHeight)
            : Rect.Empty;
        var hints = hintsHeight == 1
            ? new Rect(0, height - 1, width, 1)
            : Rect.Empty;

        return new TuiLayout(header, transcript, composer, status, hints);
    }
}
