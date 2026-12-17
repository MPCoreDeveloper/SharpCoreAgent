namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// A run of text with one pen, as a block renders it.
/// </summary>
/// <param name="Text">The text; it may contain no newline.</param>
/// <param name="Foreground">The text colour.</param>
/// <param name="Background">The background, or null to keep the surface's.</param>
/// <param name="Style">The attributes.</param>
public readonly record struct StyledSpan(string Text, Rgb Foreground, Rgb? Background = null, CellStyle Style = CellStyle.None);

/// <summary>
/// One rendered line: spans side by side, already wrapped by whoever produced it.
/// </summary>
/// <param name="Spans">The spans, left to right.</param>
public sealed record StyledLine(IReadOnlyList<StyledSpan> Spans)
{
    /// <summary>Gets an empty line.</summary>
    public static StyledLine Empty { get; } = new([]);

    /// <summary>Gets the line as plain text, for a golden file or a test.</summary>
    /// <returns>The concatenated span text.</returns>
    public string Text => string.Concat(Spans.Select(span => span.Text));

    /// <summary>Gets the width of the line in cells.</summary>
    public int Width
    {
        get
        {
            var width = 0;
            foreach (var span in Spans)
            {
                width += TextWidth.Measure(span.Text);
            }

            return width;
        }
    }

    /// <summary>Creates a line with a single span.</summary>
    /// <param name="text">The text.</param>
    /// <param name="foreground">The colour.</param>
    /// <param name="style">The attributes.</param>
    /// <returns>The line.</returns>
    public static StyledLine Of(string text, Rgb foreground, CellStyle style = CellStyle.None) =>
        new([new StyledSpan(text, foreground, null, style)]);

    /// <summary>Creates a line of spans.</summary>
    /// <param name="spans">The spans.</param>
    /// <returns>The line.</returns>
    public static StyledLine Of(params StyledSpan[] spans) => new(spans);
}

/// <summary>
/// The glyphs the renderer draws, and the ASCII set a terminal that cannot show them gets instead.
/// </summary>
/// <param name="Prompt">The composer and user prompt.</param>
/// <param name="Tool">A tool call.</param>
/// <param name="ToolResult">A tool result.</param>
/// <param name="Summary">The turn summary.</param>
/// <param name="Warning">A warning.</param>
/// <param name="Error">A failure.</param>
/// <param name="Gutter">The vertical gutter under a tool.</param>
/// <param name="Plan">The Plan radio.</param>
/// <param name="Act">The Act radio.</param>
/// <param name="OnRadio">A filled radio.</param>
/// <param name="OffRadio">An empty radio.</param>
/// <param name="Bar">The context bar cell.</param>
public sealed record Glyphs(
    string Prompt,
    string Tool,
    string Summary,
    string Warning,
    string Error,
    string Gutter,
    string Plan,
    string Act,
    string OnRadio,
    string OffRadio,
    string Bar,
    string ToolResult)
{
    /// <summary>Gets the Unicode set, which every terminal in the compatibility matrix renders.</summary>
    public static Glyphs Unicode { get; } = new(
        Prompt: "❯",
        Tool: "⏺",
        ToolResult: "⎿",
        Summary: "✻",
        Warning: "⚠",
        Error: "✗",
        Gutter: "│",
        Plan: "Plan",
        Act: "Act",
        OnRadio: "●",
        OffRadio: "○",
        Bar: "█");

    /// <summary>Gets the ASCII set, for a terminal that cannot render the Unicode one.</summary>
    public static Glyphs Ascii { get; } = new(
        Prompt: ">",
        Tool: "*",
        ToolResult: "L",
        Summary: "*",
        Warning: "!",
        Error: "x",
        Gutter: "|",
        Plan: "Plan",
        Act: "Act",
        OnRadio: "*",
        OffRadio: "o",
        Bar: "#");

    /// <summary>Gets the set a capability decides.</summary>
    /// <param name="supportsUnicode">Whether the terminal renders the product's glyphs.</param>
    /// <returns>The glyph set.</returns>
    public static Glyphs For(bool supportsUnicode) => supportsUnicode ? Unicode : Ascii;

    /// <summary>Gets a value indicating whether this is the ASCII set, which also picks ASCII rules and borders.</summary>
    public bool IsAscii => this == Ascii;
}
