namespace SharpCoreAgent.Cli.Tui.Dialogs;

/// <summary>
/// One command the palette can offer.
/// </summary>
/// <param name="Command">The slash command, as it would be typed.</param>
/// <param name="Description">What it does, in the words the help uses.</param>
/// <param name="Keys">The binding that also reaches it, if any.</param>
/// <param name="Enabled">Whether the session can run it now.</param>
public sealed record PaletteEntry(
    string Command,
    string? Description = null,
    string? Keys = null,
    bool Enabled = true);

/// <summary>
/// <c>Ctrl+K</c>: every command the session can run, filtered as you type.
/// </summary>
/// <remarks>
/// <para>
/// The filter is a case-insensitive subsequence, so <c>cmp</c> finds <c>/compact</c> and <c>thm</c> finds
/// <c>/theme</c> — the two letters someone remembers, not the word they don't. Order is the registry's order,
/// filtered, never re-sorted by score: a list that rearranges itself between keystrokes is a list where the
/// second <c>Enter</c> runs something else.
/// </para>
/// <para>
/// Disabled entries are dropped at construction. A palette that shows what the session cannot run is a list of
/// dead ends, and the requirement is that it never does.
/// </para>
/// </remarks>
public sealed class CommandPaletteDialog : Dialog
{
    /// <summary>How many matches the panel shows at once.</summary>
    public const int VisibleRows = 8;

    private readonly List<PaletteEntry> _entries;
    private readonly List<PaletteEntry> _matches = [];

    /// <summary>
    /// Creates the palette.
    /// </summary>
    /// <param name="entries">The registry's commands.</param>
    public CommandPaletteDialog(IEnumerable<PaletteEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _entries = [.. entries.Where(entry => entry.Enabled)];
        Refilter();
    }

    /// <summary>Gets what has been typed.</summary>
    public string Query { get; private set; } = string.Empty;

    /// <summary>Gets the matching entries, in registry order.</summary>
    public IReadOnlyList<PaletteEntry> Matches => _matches;

    /// <summary>Gets the highlighted index into <see cref="Matches"/>.</summary>
    public int Index { get; private set; }

    /// <summary>Gets the highlighted entry, or null when nothing matches.</summary>
    public PaletteEntry? Selection => _matches.Count == 0 ? null : _matches[Index];

    /// <summary>Gets the command chosen by <c>Enter</c>, once the dialog is accepted.</summary>
    public string? Chosen => Result == DialogResult.Accepted ? Selection?.Command : null;

    /// <inheritdoc />
    public override string Title => "Commands";

    /// <inheritdoc />
    public override IReadOnlyList<string> Hints => ["↑↓ move", "Enter run", "Esc close"];

    /// <inheritdoc />
    public override IReadOnlyList<DialogLine> Body(int width)
    {
        var lines = new List<DialogLine>
        {
            new($"> {Query}▌", DialogEmphasis.Accent),
            new(string.Empty),
        };

        if (_matches.Count == 0)
        {
            lines.Add(new DialogLine("no command matches; Backspace to widen", DialogEmphasis.Muted));
            return lines;
        }

        var start = Math.Clamp(Index - (VisibleRows / 2), 0, Math.Max(0, _matches.Count - VisibleRows));
        for (var offset = 0; offset < VisibleRows && start + offset < _matches.Count; offset++)
        {
            var position = start + offset;
            var entry = _matches[position];
            var marker = position == Index ? '▸' : ' ';
            var keys = string.IsNullOrEmpty(entry.Keys) ? string.Empty : $"  {entry.Keys}";
            var text = $"{marker} {entry.Command}{keys}";
            if (!string.IsNullOrEmpty(entry.Description))
            {
                text += $"  {entry.Description}";
            }

            lines.Add(new DialogLine(
                TextWidth.Truncate(text, Math.Max(1, width)),
                position == Index ? DialogEmphasis.Accent : DialogEmphasis.Normal));
        }

        lines.Add(new DialogLine($"{_matches.Count} of {_entries.Count}", DialogEmphasis.Muted));
        return lines;
    }

    /// <inheritdoc />
    public override bool OnKey(TerminalKey key)
    {
        switch (key.Kind)
        {
            case TerminalKeyKind.Character when !key.Control && !key.Alt:
                Query += (char)key.Character.Value;
                Refilter();
                return true;
            case TerminalKeyKind.Backspace when Query.Length > 0:
                Query = Query[..^1];
                Refilter();
                return true;
            case TerminalKeyKind.Up:
                Move(-1);
                return true;
            case TerminalKeyKind.Down:
                Move(1);
                return true;
            case TerminalKeyKind.PageUp:
                Move(-VisibleRows);
                return true;
            case TerminalKeyKind.PageDown:
                Move(VisibleRows);
                return true;
            case TerminalKeyKind.Home:
                Index = 0;
                return true;
            case TerminalKeyKind.End:
                Index = Math.Max(0, _matches.Count - 1);
                return true;
            case TerminalKeyKind.Enter when Selection is not null:
                Accept();
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Answers whether a command matches a query, as a case-insensitive subsequence.
    /// </summary>
    /// <param name="text">The text to search, usually the command.</param>
    /// <param name="query">What was typed.</param>
    /// <returns>Whether every character of the query appears in order.</returns>
    public static bool IsMatch(string text, string query)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(query);

        var position = 0;
        foreach (var wanted in query)
        {
            if (char.IsWhiteSpace(wanted))
            {
                continue;
            }

            while (position < text.Length && char.ToLowerInvariant(text[position]) != char.ToLowerInvariant(wanted))
            {
                position++;
            }

            if (position >= text.Length)
            {
                return false;
            }

            position++;
        }

        return true;
    }

    private void Move(int delta)
    {
        if (_matches.Count == 0)
        {
            return;
        }

        Index = ((Index + delta) % _matches.Count + _matches.Count) % _matches.Count;
    }

    private void Refilter()
    {
        _matches.Clear();
        foreach (var entry in _entries)
        {
            var haystack = string.IsNullOrEmpty(entry.Description)
                ? entry.Command
                : $"{entry.Command} {entry.Description}";
            if (IsMatch(haystack, Query))
            {
                _matches.Add(entry);
            }
        }

        Index = 0;
    }
}
