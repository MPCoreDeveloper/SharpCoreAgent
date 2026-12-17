namespace SharpCoreAgent.Cli.Tui.Dialogs;

/// <summary>
/// Help, rendered from the text the CLI already prints rather than from a second copy written for the panel.
/// </summary>
/// <remarks>
/// <para>
/// <c>sharpcoreagent --help</c> and <c>/help</c> have to say the same thing, or one of them is wrong. The panel
/// therefore reads <see cref="HelpText.ChatCommands"/>, the same string the console prints, and only decides
/// how each line looks: a command in the act accent, a heading bold, prose plain. When a command is added the
/// panel inherits it with no change here.
/// </para>
/// <para>
/// The list is longer than a panel, so Up/Down and PageUp/PageDown scroll it. The dialog keeps its own offset
/// rather than growing the panel: a modal that covers the whole screen has stopped being a dialog.
/// </para>
/// </remarks>
public sealed class HelpDialog : Dialog
{
    private readonly List<(string Text, DialogEmphasis Emphasis)> _lines;

    /// <summary>
    /// Creates the dialog from text.
    /// </summary>
    /// <param name="text">The help body; each line is classified as command, heading or prose.</param>
    public HelpDialog(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        _lines = [];
        foreach (var raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Length == 0)
            {
                _lines.Add((string.Empty, DialogEmphasis.Normal));
            }
            else if (line.TrimStart().StartsWith('/'))
            {
                _lines.Add((line, DialogEmphasis.Accent));
            }
            else if (line.EndsWith(':'))
            {
                _lines.Add((line, DialogEmphasis.Strong));
            }
            else
            {
                _lines.Add((line, DialogEmphasis.Normal));
            }
        }
    }

    /// <summary>Gets the first line shown.</summary>
    public int Offset { get; private set; }

    /// <summary>Gets the number of body lines, for a test that scrolls to the end.</summary>
    public int LineCount => _lines.Count;

    /// <inheritdoc />
    public override string Title => "Help";

    /// <inheritdoc />
    public override IReadOnlyList<string> Hints => ["↑↓ scroll", "Esc close"];

    /// <summary>
    /// Builds the dialog from the CLI's own help text.
    /// </summary>
    /// <returns>The dialog.</returns>
    public static HelpDialog Create()
    {
        var text = string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{HelpText.ChatCommands}\n{HelpText.Hint}\n");
        return new HelpDialog(text);
    }

    /// <inheritdoc />
    public override IReadOnlyList<DialogLine> Body(int width)
    {
        return [.. _lines
            .Skip(Offset)
            .Select(line => new DialogLine(TextWidth.Truncate(line.Text, Math.Max(1, width)), line.Emphasis))];
    }

    /// <inheritdoc />
    public override bool OnKey(TerminalKey key)
    {
        switch (key.Kind)
        {
            case TerminalKeyKind.Up:
                Scroll(-1);
                return true;
            case TerminalKeyKind.Down:
                Scroll(1);
                return true;
            case TerminalKeyKind.PageUp:
                Scroll(-ListPickerDialog.VisibleRows);
                return true;
            case TerminalKeyKind.PageDown:
                Scroll(ListPickerDialog.VisibleRows);
                return true;
            case TerminalKeyKind.Home:
                Offset = 0;
                return true;
            case TerminalKeyKind.End:
                Offset = Math.Max(0, _lines.Count - 1);
                return true;
            default:
                return false;
        }
    }

    private void Scroll(int delta) =>
        Offset = Math.Clamp(Offset + delta, 0, Math.Max(0, _lines.Count - 1));
}
