namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// The terminal as the host sees it: a size, a pen and a stream of keys.
/// </summary>
/// <remarks>
/// The abstraction exists so the host can be driven by a script in a test and by a real console in a session.
/// Only <see cref="ConsoleTerminal"/> touches <see cref="Console"/>; everything above it works in
/// <see cref="TerminalKey"/> and escape-neutral calls.
/// </remarks>
public interface ITerminal
{
    /// <summary>Gets a value indicating whether both input and output are a terminal.</summary>
    bool IsInteractive { get; }

    /// <summary>Gets the number of columns.</summary>
    int Width { get; }

    /// <summary>Gets the number of rows.</summary>
    int Height { get; }

    /// <summary>Gets how many colours the terminal can take.</summary>
    ColorDepth Depth { get; }

    /// <summary>Gets a value indicating whether the terminal can render the product's glyphs.</summary>
    bool SupportsUnicode { get; }

    /// <summary>Writes text, escapes included, without flushing.</summary>
    /// <param name="text">The text.</param>
    void Write(string text);

    /// <summary>Flushes what was written.</summary>
    void Flush();

    /// <summary>Gets a value indicating whether a key is waiting, so a frame can be painted while the session is idle.</summary>
    bool KeyAvailable { get; }

    /// <summary>Blocks until the next key arrives.</summary>
    /// <returns>The key.</returns>
    TerminalKey ReadKey();

    /// <summary>Switches to the alternate screen, which leaves the shell's scrollback untouched.</summary>
    void EnterAlternateScreen();

    /// <summary>Leaves the alternate screen and restores the shell's view.</summary>
    void LeaveAlternateScreen();

    /// <summary>Hides the cursor while the host paints.</summary>
    void HideCursor();

    /// <summary>Shows the cursor again.</summary>
    void ShowCursor();

    /// <summary>Tells the terminal to wrap a paste in markers, so a pasted newline is not a submitted prompt.</summary>
    void EnableBracketedPaste();

    /// <summary>Turns the paste markers off again.</summary>
    void DisableBracketedPaste();

    /// <summary>Sets the window or tab title.</summary>
    /// <param name="title">The title.</param>
    void SetTitle(string title);
}
