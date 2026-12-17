namespace SharpCoreAgent.Cli.Tui.Dialogs;

/// <summary>
/// One row in a picker.
/// </summary>
/// <param name="Id">The value the picker returns; stable across label changes.</param>
/// <param name="Label">The text the reader chooses by.</param>
/// <param name="Detail">A second column: a variant, capabilities, a timestamp.</param>
/// <param name="Enabled">Whether choosing it is allowed; a disabled row is skipped and shown as unavailable.</param>
public sealed record PickerItem(string Id, string Label, string? Detail = null, bool Enabled = true);

/// <summary>
/// A list with a cursor: the shape every "choose one" dialog in this product shares.
/// </summary>
/// <remarks>
/// The picker previews while the cursor moves and puts the original back when it is dismissed. That is what
/// makes a theme list readable — you see the palette, not the name of the palette — and it is the reason
/// <see cref="Cancel"/> and accept are different paths rather than one "close".
/// </remarks>
public class ListPickerDialog : Dialog
{
    /// <summary>How many rows the panel shows at once.</summary>
    public const int VisibleRows = 10;

    private readonly string _title;
    private readonly List<PickerItem> _items;
    private readonly Action<PickerItem>? _onHighlight;
    private readonly Action? _onRestore;

    /// <summary>
    /// Creates a picker.
    /// </summary>
    /// <param name="title">The panel title.</param>
    /// <param name="items">The rows, in display order.</param>
    /// <param name="selectedId">The row to start on, or null for the first enabled one.</param>
    /// <param name="onHighlight">Called with each row the cursor lands on, for a live preview.</param>
    /// <param name="onRestore">Called when the picker is dismissed, to undo the preview.</param>
    public ListPickerDialog(
        string title,
        IReadOnlyList<PickerItem> items,
        string? selectedId = null,
        Action<PickerItem>? onHighlight = null,
        Action? onRestore = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(items);

        _title = title;
        _items = [.. items];
        _onHighlight = onHighlight;
        _onRestore = onRestore;

        var start = selectedId is null
            ? -1
            : _items.FindIndex(item => string.Equals(item.Id, selectedId, StringComparison.Ordinal));
        Index = start >= 0 ? start : FirstEnabled(0, 1);
        if (Index < 0)
        {
            Index = 0;
        }
    }

    /// <summary>Gets the highlighted row.</summary>
    public int Index { get; private set; }

    /// <summary>Gets the highlighted item, or null when the list is empty.</summary>
    public PickerItem? Selection => _items.Count == 0 ? null : _items[Index];

    /// <summary>Gets the chosen id, once the picker is accepted.</summary>
    public string? SelectedId => Result == DialogResult.Accepted ? Selection?.Id : null;

    /// <inheritdoc />
    public override string Title => _title;

    /// <inheritdoc />
    public override IReadOnlyList<string> Hints => ["↑↓ preview", "Enter choose", "Esc keep current"];

    /// <inheritdoc />
    public override IReadOnlyList<DialogLine> Body(int width)
    {
        if (_items.Count == 0)
        {
            return [new DialogLine("nothing to choose from", DialogEmphasis.Muted)];
        }

        var lines = new List<DialogLine>();
        var start = Math.Clamp(Index - (VisibleRows / 2), 0, Math.Max(0, _items.Count - VisibleRows));

        for (var offset = 0; offset < VisibleRows && start + offset < _items.Count; offset++)
        {
            var position = start + offset;
            var item = _items[position];
            var marker = position == Index ? '▸' : ' ';
            var text = $"{marker} {item.Label}";
            if (!string.IsNullOrEmpty(item.Detail))
            {
                text += $"  {item.Detail}";
            }

            if (!item.Enabled)
            {
                text += "  (unavailable)";
            }

            var emphasis = (position, item.Enabled) switch
            {
                (_, false) => DialogEmphasis.Muted,
                var (index, _) when index == Index => DialogEmphasis.Accent,
                _ => DialogEmphasis.Normal,
            };

            lines.Add(new DialogLine(TextWidth.Truncate(text, Math.Max(1, width)), emphasis));
        }

        lines.Add(new DialogLine($"{Index + 1} of {_items.Count}", DialogEmphasis.Muted));
        return lines;
    }

    /// <inheritdoc />
    public override bool OnKey(TerminalKey key)
    {
        switch (key.Kind)
        {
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
                MoveTo(FirstEnabled(0, 1));
                return true;
            case TerminalKeyKind.End:
                MoveTo(FirstEnabled(_items.Count - 1, -1));
                return true;
            case TerminalKeyKind.Enter when Selection is { Enabled: true }:
                Accept();
                return true;
            default:
                return false;
        }
    }

    /// <inheritdoc />
    public override void Cancel()
    {
        base.Cancel();
        _onRestore?.Invoke();
    }

    private void Move(int delta)
    {
        if (_items.Count == 0)
        {
            return;
        }

        var next = FirstEnabled(Index + delta, Math.Sign(delta));
        if (next >= 0)
        {
            MoveTo(next);
        }
    }

    private void MoveTo(int index)
    {
        if (index < 0 || index >= _items.Count)
        {
            return;
        }

        Index = index;
        _onHighlight?.Invoke(_items[Index]);
    }

    private int FirstEnabled(int from, int step)
    {
        for (var index = from; index >= 0 && index < _items.Count; index += step)
        {
            if (_items[index].Enabled)
            {
                return index;
            }
        }

        return -1;
    }
}
