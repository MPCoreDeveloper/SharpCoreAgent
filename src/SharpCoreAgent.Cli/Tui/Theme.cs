namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// Whether a palette is meant for a dark or a light background.
/// </summary>
public enum ThemeVariant
{
    /// <summary>Light text on a dark surface.</summary>
    Dark,

    /// <summary>Dark text on a light surface.</summary>
    Light,
}

/// <summary>
/// The accent colours a theme paints its states with: the two modes, the two outcomes and the two greys.
/// </summary>
/// <param name="Act">Act mode, the prompt glyph and the selection.</param>
/// <param name="Plan">Plan mode and plan headings.</param>
/// <param name="Success">A passing result, an added line, a closed verification.</param>
/// <param name="Error">A failure, a removed line, a refused approval.</param>
/// <param name="Warning">A compaction, an unverified turn, a budget near its ceiling.</param>
/// <param name="Muted">Timings, hints and reasoning, one step quieter than the body.</param>
public sealed record ThemeAccents(Rgb Act, Rgb Plan, Rgb Success, Rgb Error, Rgb Warning, Rgb Muted);

/// <summary>
/// The colours a code block uses, so a fence in an answer reads like a fence in an editor.
/// </summary>
/// <param name="Keyword">Language keywords.</param>
/// <param name="Type">Type and namespace names.</param>
/// <param name="StringLiteral">String literals.</param>
/// <param name="Number">Numeric literals.</param>
/// <param name="Comment">Comments.</param>
/// <param name="Function">Method and function names.</param>
/// <param name="Property">Properties, fields and XML attributes.</param>
/// <param name="Punctuation">Braces, semicolons and operators.</param>
public sealed record ThemeSyntax(
    Rgb Keyword,
    Rgb Type,
    Rgb StringLiteral,
    Rgb Number,
    Rgb Comment,
    Rgb Function,
    Rgb Property,
    Rgb Punctuation);

/// <summary>
/// The tinted surfaces a unified diff uses.
/// </summary>
/// <param name="AddedBackground">The row background for an added line.</param>
/// <param name="RemovedBackground">The row background for a removed line.</param>
/// <param name="AddedSign">The <c>+</c> sign and its line number.</param>
/// <param name="RemovedSign">The <c>-</c> sign and its line number.</param>
/// <param name="LineNumber">The line-number column on a context row.</param>
public sealed record ThemeDiff(
    Rgb AddedBackground,
    Rgb RemovedBackground,
    Rgb AddedSign,
    Rgb RemovedSign,
    Rgb LineNumber);

/// <summary>
/// A palette resolved against a background, ready to paint: the same shape the TUI and the web page use.
/// </summary>
/// <remarks>
/// <see cref="Background"/> is what the renderer paints over the terminal, and it is <see langword="null"/>
/// for the <c>auto</c> theme because that theme keeps whatever the terminal already shows. Contrast is
/// computed against <see cref="Surface"/>, which is the detected or assumed background in that case, so a
/// theme test and a live frame still agree.
/// </remarks>
public sealed record Theme
{
    /// <summary>Gets the identifier a setting and the palette store.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the human-readable name.</summary>
    public required string Label { get; init; }

    /// <summary>Gets whether the palette targets a dark or a light surface.</summary>
    public required ThemeVariant Variant { get; init; }

    /// <summary>Gets the background to paint, or <see langword="null"/> to keep the terminal's own.</summary>
    public Rgb? Background { get; init; }

    /// <summary>Gets the background contrast is measured against.</summary>
    public required Rgb Surface { get; init; }

    /// <summary>Gets the dialog and composer surface, one perceptual step above the background.</summary>
    public required Rgb Raised { get; init; }

    /// <summary>Gets the body text colour.</summary>
    public required Rgb Text { get; init; }

    /// <summary>Gets the accent colours.</summary>
    public required ThemeAccents Accents { get; init; }

    /// <summary>Gets the code colours.</summary>
    public required ThemeSyntax Syntax { get; init; }

    /// <summary>Gets the diff surfaces.</summary>
    public required ThemeDiff Diff { get; init; }

    /// <summary>Gets the colour a selected row uses, which is the Act accent.</summary>
    public Rgb Selection => Accents.Act;

    /// <summary>Gets black or white on the selection, whichever contrasts more.</summary>
    public Rgb TextOnSelection => Selection.RelativeLuminance > 0.179 ? Rgb.Black : Rgb.White;
}
