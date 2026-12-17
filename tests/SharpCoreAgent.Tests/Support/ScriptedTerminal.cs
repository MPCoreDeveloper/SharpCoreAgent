using System.Text;
using SharpCoreAgent.Cli.Tui;

namespace SharpCoreAgent.Tests.Support;

/// <summary>
/// A terminal a test drives: keys in, escape output out, with no console behind it.
/// </summary>
public sealed class ScriptedTerminal : ITerminal
{
    private readonly Queue<TerminalKey> _keys = new();
    private readonly StringBuilder _output = new();

    /// <inheritdoc />
    public bool IsInteractive { get; set; } = true;

    /// <inheritdoc />
    public int Width { get; set; } = 80;

    /// <inheritdoc />
    public int Height { get; set; } = 24;

    /// <inheritdoc />
    public ColorDepth Depth { get; set; } = ColorDepth.TrueColor;

    /// <inheritdoc />
    public bool SupportsUnicode { get; set; } = true;

    /// <summary>Gets everything written to the terminal.</summary>
    public string Output => _output.ToString();

    /// <summary>Gets how many times the output was flushed.</summary>
    public int Flushes { get; private set; }

    /// <summary>Gets a value indicating whether the alternate screen was entered and not yet left.</summary>
    public bool AlternateScreen { get; private set; }

    /// <summary>Gets a value indicating whether paste markers were enabled and not yet disabled.</summary>
    public bool BracketedPaste { get; private set; }

    /// <summary>Queues keys for <see cref="ReadKey"/>.</summary>
    /// <param name="keys">The keys, in order.</param>
    public void Enqueue(params TerminalKey[] keys)
    {
        foreach (var key in keys)
        {
            _keys.Enqueue(key);
        }
    }

    /// <inheritdoc />
    public void Write(string text) => _output.Append(text);

    /// <inheritdoc />
    public void Flush() => Flushes++;

    /// <inheritdoc />
    public TerminalKey ReadKey() =>
        _keys.Count > 0 ? _keys.Dequeue() : TerminalKey.Press(TerminalKeyKind.Unknown);

    /// <inheritdoc />
    public bool KeyAvailable => _keys.Count > 0;

    /// <inheritdoc />
    public void EnterAlternateScreen()
    {
        _output.Append("\u001b[?1049h");
        AlternateScreen = true;
    }

    /// <inheritdoc />
    public void LeaveAlternateScreen()
    {
        _output.Append("\u001b[?1049l");
        AlternateScreen = false;
    }

    /// <inheritdoc />
    public void HideCursor() => _output.Append("\u001b[?25l");

    /// <inheritdoc />
    public void ShowCursor() => _output.Append("\u001b[?25h");

    /// <inheritdoc />
    public void EnableBracketedPaste()
    {
        _output.Append("\u001b[?2004h");
        BracketedPaste = true;
    }

    /// <inheritdoc />
    public void DisableBracketedPaste()
    {
        _output.Append("\u001b[?2004l");
        BracketedPaste = false;
    }

    /// <inheritdoc />
    public void SetTitle(string title) => _output.Append($"\u001b]0;{title}\u0007");
}
