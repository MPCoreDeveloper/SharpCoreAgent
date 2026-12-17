using System.Text;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// The real terminal: the one place in the product that touches <see cref="Console"/> for the TUI.
/// </summary>
/// <remarks>
/// Keys arrive as <see cref="ConsoleKeyInfo"/>, which .NET already decodes from the platform's escape
/// sequences, so this type translates rather than parses. Control letters (<c>Ctrl+K</c>) keep their
/// character so a key map can name them the way a developer does; function keys and navigation keys become
/// kinds. Bracketed paste is toggled here because it is a terminal mode; the markers are consumed by the
/// composer's reader, which owns the paste body.
/// </remarks>
public sealed class ConsoleTerminal : ITerminal
{
    private const string AlternateScreenOn = "\u001b[?1049h";
    private const string AlternateScreenOff = "\u001b[?1049l";
    private const string CursorHide = "\u001b[?25l";
    private const string CursorShow = "\u001b[?25h";
    private const string BracketedPasteOn = "\u001b[?2004h";
    private const string BracketedPasteOff = "\u001b[?2004l";

    /// <summary>
    /// Creates the terminal and probes what it can do.
    /// </summary>
    public ConsoleTerminal()
    {
        IsInteractive = !Console.IsInputRedirected && !Console.IsOutputRedirected;
        Depth = ColorQuantizer.Detect(
            Environment.GetEnvironmentVariable("COLORTERM"),
            Environment.GetEnvironmentVariable("TERM"));
        SupportsUnicode = Console.OutputEncoding.CodePage == Encoding.UTF8.CodePage;
    }

    /// <inheritdoc />
    public bool IsInteractive { get; }

    /// <inheritdoc />
    public bool KeyAvailable
    {
        get
        {
            // `Console.KeyAvailable` throws when the input is not a console (a pipe, a unit-test host), which
            // is the same situation IsInteractive already describes, so the guard is the answer rather than a
            // second source of truth.
            if (!IsInteractive)
            {
                return false;
            }

            try
            {
                return Console.KeyAvailable;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }
    }

    /// <inheritdoc />
    public int Width => Measure(() => Console.WindowWidth, fallback: 80);

    /// <inheritdoc />
    public int Height => Measure(() => Console.WindowHeight, fallback: 24);

    /// <inheritdoc />
    public ColorDepth Depth { get; }

    /// <inheritdoc />
    public bool SupportsUnicode { get; }

    /// <inheritdoc />
    public void Write(string text) => Console.Out.Write(text);

    /// <inheritdoc />
    public void Flush() => Console.Out.Flush();

    /// <inheritdoc />
    public TerminalKey ReadKey()
    {
        if (!IsInteractive)
        {
            return TerminalKey.Press(TerminalKeyKind.Unknown);
        }

        var info = Console.ReadKey(intercept: true);
        var modifiers = info.Modifiers;

        return info.Key switch
        {
            ConsoleKey.Enter => TerminalKey.Press(TerminalKeyKind.Enter, modifiers),
            ConsoleKey.Tab => TerminalKey.Press(TerminalKeyKind.Tab, modifiers),
            ConsoleKey.Escape => TerminalKey.Press(TerminalKeyKind.Escape, modifiers),
            ConsoleKey.Backspace => TerminalKey.Press(TerminalKeyKind.Backspace, modifiers),
            ConsoleKey.Delete => TerminalKey.Press(TerminalKeyKind.Delete, modifiers),
            ConsoleKey.Insert => TerminalKey.Press(TerminalKeyKind.Insert, modifiers),
            ConsoleKey.UpArrow => TerminalKey.Press(TerminalKeyKind.Up, modifiers),
            ConsoleKey.DownArrow => TerminalKey.Press(TerminalKeyKind.Down, modifiers),
            ConsoleKey.LeftArrow => TerminalKey.Press(TerminalKeyKind.Left, modifiers),
            ConsoleKey.RightArrow => TerminalKey.Press(TerminalKeyKind.Right, modifiers),
            ConsoleKey.Home => TerminalKey.Press(TerminalKeyKind.Home, modifiers),
            ConsoleKey.End => TerminalKey.Press(TerminalKeyKind.End, modifiers),
            ConsoleKey.PageUp => TerminalKey.Press(TerminalKeyKind.PageUp, modifiers),
            ConsoleKey.PageDown => TerminalKey.Press(TerminalKeyKind.PageDown, modifiers),
            >= ConsoleKey.F1 and <= ConsoleKey.F24 => new TerminalKey(
                TerminalKeyKind.Function,
                Modifiers: modifiers,
                Function: info.Key - ConsoleKey.F1 + 1),
            _ => FromCharacter(info, modifiers),
        };
    }

    /// <inheritdoc />
    public void EnterAlternateScreen() => Write(AlternateScreenOn);

    /// <inheritdoc />
    public void LeaveAlternateScreen() => Write(AlternateScreenOff);

    /// <inheritdoc />
    public void HideCursor() => Write(CursorHide);

    /// <inheritdoc />
    public void ShowCursor() => Write(CursorShow);

    /// <inheritdoc />
    public void EnableBracketedPaste() => Write(BracketedPasteOn);

    /// <inheritdoc />
    public void DisableBracketedPaste() => Write(BracketedPasteOff);

    /// <inheritdoc />
    public void SetTitle(string title) => Write($"\u001b]0;{title}\u0007");

    private static TerminalKey FromCharacter(ConsoleKeyInfo info, ConsoleModifiers modifiers)
    {
        if (info.Key is >= ConsoleKey.A and <= ConsoleKey.Z && modifiers.HasFlag(ConsoleModifiers.Control))
        {
            // Ctrl+C and friends arrive with a control character in KeyChar; the letter is what a developer types.
            return TerminalKey.FromCharacter(new Rune((char)('A' + (info.Key - ConsoleKey.A))), modifiers);
        }

        if (char.IsControl(info.KeyChar))
        {
            return info.KeyChar switch
            {
                '\r' or '\n' => TerminalKey.Press(TerminalKeyKind.Enter, modifiers),
                '\t' => TerminalKey.Press(TerminalKeyKind.Tab, modifiers),
                '\u001b' => TerminalKey.Press(TerminalKeyKind.Escape, modifiers),
                _ => TerminalKey.Press(TerminalKeyKind.Unknown, modifiers),
            };
        }

        return TerminalKey.FromCharacter(new Rune(info.KeyChar), modifiers);
    }

    private static int Measure(Func<int> read, int fallback)
    {
        try
        {
            var value = read();
            return value > 0 ? value : fallback;
        }
        catch (IOException)
        {
            return fallback;
        }
    }
}
