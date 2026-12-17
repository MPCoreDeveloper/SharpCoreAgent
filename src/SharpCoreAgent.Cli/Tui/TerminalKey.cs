using System.Text;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// What a key press means to the host, independent of the platform that decoded it.
/// </summary>
public enum TerminalKeyKind
{
    /// <summary>A printable character.</summary>
    Character,

    /// <summary>Enter, which sends or confirms depending on focus.</summary>
    Enter,

    /// <summary>Tab, which toggles Plan/Act in this product.</summary>
    Tab,

    /// <summary>Backspace.</summary>
    Backspace,

    /// <summary>Escape, which closes a dialog or aborts.</summary>
    Escape,

    /// <summary>Delete.</summary>
    Delete,

    /// <summary>Insert.</summary>
    Insert,

    /// <summary>Arrow up.</summary>
    Up,

    /// <summary>Arrow down.</summary>
    Down,

    /// <summary>Arrow left.</summary>
    Left,

    /// <summary>Arrow right.</summary>
    Right,

    /// <summary>Home.</summary>
    Home,

    /// <summary>End.</summary>
    End,

    /// <summary>Page up.</summary>
    PageUp,

    /// <summary>Page down.</summary>
    PageDown,

    /// <summary>A function key.</summary>
    Function,

    /// <summary>A bracketed-paste body, already decoded.</summary>
    Paste,

    /// <summary>A key this build does not name.</summary>
    Unknown,
}

/// <summary>
/// One key press, or one paste, as the host handles it.
/// </summary>
/// <param name="Kind">What kind of key it is.</param>
/// <param name="Character">The character when <paramref name="Kind"/> is <see cref="TerminalKeyKind.Character"/>.</param>
/// <param name="Modifiers">Ctrl, Alt and Shift as the platform reported them.</param>
/// <param name="Function">The function-key number when <paramref name="Kind"/> is <see cref="TerminalKeyKind.Function"/>.</param>
/// <param name="Text">The pasted text when <paramref name="Kind"/> is <see cref="TerminalKeyKind.Paste"/>.</param>
public readonly record struct TerminalKey(
    TerminalKeyKind Kind,
    Rune Character = default,
    ConsoleModifiers Modifiers = default,
    int Function = 0,
    string? Text = null)
{
    /// <summary>Gets a value indicating whether Ctrl was held.</summary>
    public bool Control => Modifiers.HasFlag(ConsoleModifiers.Control);

    /// <summary>Gets a value indicating whether Alt was held.</summary>
    public bool Alt => Modifiers.HasFlag(ConsoleModifiers.Alt);

    /// <summary>Gets a value indicating whether Shift was held.</summary>
    public bool Shift => Modifiers.HasFlag(ConsoleModifiers.Shift);

    /// <summary>Creates a printable-key event.</summary>
    /// <param name="character">The character.</param>
    /// <param name="modifiers">The modifiers.</param>
    /// <returns>The key.</returns>
    public static TerminalKey FromCharacter(Rune character, ConsoleModifiers modifiers = default) =>
        new(TerminalKeyKind.Character, character, modifiers);

    /// <summary>Creates a named-key event.</summary>
    /// <param name="kind">The key.</param>
    /// <param name="modifiers">The modifiers.</param>
    /// <returns>The key.</returns>
    public static TerminalKey Press(TerminalKeyKind kind, ConsoleModifiers modifiers = default) =>
        new(kind, default, modifiers);

    /// <summary>Creates a paste event.</summary>
    /// <param name="text">The pasted text.</param>
    /// <returns>The paste.</returns>
    public static TerminalKey Paste(string text) => new(TerminalKeyKind.Paste, Text: text);

    /// <summary>
    /// Gets the chord a key map is written in, such as <c>Ctrl+K</c> or <c>Shift+Tab</c>.
    /// </summary>
    /// <returns>The chord text, or <see cref="string.Empty"/> for a key with no stable name.</returns>
    public string ToChord()
    {
        var builder = new StringBuilder();
        if (Control)
        {
            builder.Append("Ctrl+");
        }

        if (Alt)
        {
            builder.Append("Alt+");
        }

        if (Shift)
        {
            builder.Append("Shift+");
        }

        builder.Append(Kind switch
        {
            TerminalKeyKind.Character when Rune.IsLetterOrDigit(Character) => Rune.ToUpperInvariant(Character).ToString(),
            TerminalKeyKind.Character => Character.ToString(),
            TerminalKeyKind.Function => $"F{Function}",
            TerminalKeyKind.Paste => "Paste",
            TerminalKeyKind.Unknown => string.Empty,
            _ => Kind.ToString(),
        });

        return builder.ToString();
    }

    /// <inheritdoc />
    public override string ToString() => ToChord();
}
