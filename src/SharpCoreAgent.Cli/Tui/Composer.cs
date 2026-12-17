namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// One entry a completer offers.
/// </summary>
/// <param name="Text">The text that replaces the prefix.</param>
/// <param name="Description">An optional second line, such as a file's directory.</param>
public sealed record CompletionItem(string Text, string? Description = null);

/// <summary>
/// Suggests completions for the token the cursor is in.
/// </summary>
/// <remarks>
/// The composer asks; it never knows whether the answer comes from a file list, a command registry or nothing.
/// That is the seam P1 fills with `@`-mentions and the slash palette.
/// </remarks>
public interface ICompleter
{
    /// <summary>
    /// Completes a prefix.
    /// </summary>
    /// <param name="prefix">The text from the start of the token to the caret, markers included.</param>
    /// <returns>The candidates, best first; empty when there is nothing to offer.</returns>
    IReadOnlyList<CompletionItem> Complete(string prefix);
}

/// <summary>
/// A completer that offers nothing, so the composer can ship before the file index does.
/// </summary>
public sealed class NullCompleter : ICompleter
{
    /// <summary>Gets the shared instance.</summary>
    public static NullCompleter Instance { get; } = new();

    private NullCompleter()
    {
    }

    /// <inheritdoc />
    public IReadOnlyList<CompletionItem> Complete(string prefix) => [];
}

/// <summary>
/// The multi-line prompt: text, caret, selection, undo/redo, word motions and paste.
/// </summary>
/// <remarks>
/// <para>
/// The composer is a text buffer and a caret, not a renderer: <see cref="Layout"/> answers which rows a region
/// shows and where the caret sits in them, and the renderer paints that. Keeping the two apart is what lets the
/// same buffer be tested by a key script and painted by a frame.
/// </para>
/// <para>
/// A paste larger than <see cref="PasteThreshold"/> characters is stored once and replaced by a marker, because
/// a 200 KB stack trace in a text box makes every subsequent keystroke copy it. <see cref="ExpandedText"/> puts
/// the bytes back for the request.
/// </para>
/// </remarks>
public sealed class Composer
{
    /// <summary>The number of characters above which a paste becomes a marker.</summary>
    public const int PasteThreshold = 2_000;

    private readonly Stack<Snapshot> _undo = new();
    private readonly Stack<Snapshot> _redo = new();
    private readonly Dictionary<string, string> _pastes = new(StringComparer.Ordinal);
    private string _text = string.Empty;
    private int _cursor;
    private int _anchor;

    /// <summary>Gets the text as it is displayed, markers included.</summary>
    public string Text => _text;

    /// <summary>Gets the caret offset, 0 to <see cref="Length"/>.</summary>
    public int Cursor => _cursor;

    /// <summary>Gets the number of characters in the buffer.</summary>
    public int Length => _text.Length;

    /// <summary>Gets a value indicating whether a selection is active.</summary>
    public bool HasSelection => _anchor != _cursor;

    /// <summary>Gets the selection, with a start that never exceeds its end.</summary>
    public (int Start, int Length) Selection => _anchor <= _cursor
        ? (_anchor, _cursor - _anchor)
        : (_cursor, _anchor - _cursor);

    /// <summary>Gets a value indicating whether an undo step is available.</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>Gets a value indicating whether a redo step is available.</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>
    /// Gets the text with every paste marker replaced by the bytes it stands for — what a request sends.
    /// </summary>
    public string ExpandedText
    {
        get
        {
            if (_pastes.Count == 0)
            {
                return _text;
            }

            var expanded = _text;
            foreach (var (marker, content) in _pastes)
            {
                expanded = expanded.Replace(marker, content, StringComparison.Ordinal);
            }

            return expanded;
        }
    }

    /// <summary>
    /// Replaces the buffer.
    /// </summary>
    /// <param name="text">The new text.</param>
    public void SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        PushUndo();
        _text = text;
        _cursor = text.Length;
        _anchor = _cursor;
    }

    /// <summary>
    /// Empties the buffer and forgets the paste markers.
    /// </summary>
    public void Clear()
    {
        PushUndo();
        _text = string.Empty;
        _cursor = 0;
        _anchor = 0;
        _pastes.Clear();
    }

    /// <summary>
    /// Inserts text at the caret, replacing the selection.
    /// </summary>
    /// <param name="text">The text; newlines are allowed.</param>
    public void Insert(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0)
        {
            return;
        }

        PushUndo();
        ReplaceSelection(text);
    }

    /// <summary>
    /// Inserts a newline at the caret.
    /// </summary>
    public void Newline() => Insert("\n");

    /// <summary>
    /// Handles a paste: small text is inserted, large text becomes one marker.
    /// </summary>
    /// <param name="text">The pasted text.</param>
    /// <returns>The marker when the paste was collapsed, or null when it was inserted whole.</returns>
    public string? Paste(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length <= PasteThreshold)
        {
            Insert(text);
            return null;
        }

        PushUndo();
        var marker = string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"[paste #{_pastes.Count + 1}: {text.Length:n0} chars]");
        _pastes[marker] = text;
        ReplaceSelection(marker);
        return marker;
    }

    /// <summary>
    /// Deletes the selection, or the character before the caret.
    /// </summary>
    public void Backspace()
    {
        if (HasSelection)
        {
            PushUndo();
            ReplaceSelection(string.Empty);
            return;
        }

        if (_cursor == 0)
        {
            return;
        }

        PushUndo();
        var start = PreviousBoundary(_cursor);
        _text = _text.Remove(start, _cursor - start);
        _cursor = start;
        _anchor = start;
    }

    /// <summary>
    /// Deletes the selection, or the character after the caret.
    /// </summary>
    public void Delete()
    {
        if (HasSelection)
        {
            PushUndo();
            ReplaceSelection(string.Empty);
            return;
        }

        if (_cursor >= _text.Length)
        {
            return;
        }

        PushUndo();
        var end = NextBoundary(_cursor);
        _text = _text.Remove(_cursor, end - _cursor);
        _anchor = _cursor;
    }

    /// <summary>
    /// Deletes the word before the caret.
    /// </summary>
    public void DeleteWordBackward()
    {
        if (HasSelection)
        {
            PushUndo();
            ReplaceSelection(string.Empty);
            return;
        }

        if (_cursor == 0)
        {
            return;
        }

        PushUndo();
        var start = WordStart(_cursor);
        _text = _text.Remove(start, _cursor - start);
        _cursor = start;
        _anchor = start;
    }

    /// <summary>Moves the caret one character left, collapsing a selection first.</summary>
    /// <param name="extend">Whether to extend the selection instead of collapsing it.</param>
    public void MoveLeft(bool extend = false)
    {
        if (!extend && HasSelection)
        {
            _cursor = Selection.Start;
            _anchor = _cursor;
            return;
        }

        if (_cursor > 0)
        {
            _cursor = PreviousBoundary(_cursor);
        }

        if (!extend)
        {
            _anchor = _cursor;
        }
    }

    /// <summary>Moves the caret one character right, collapsing a selection first.</summary>
    /// <param name="extend">Whether to extend the selection instead of collapsing it.</param>
    public void MoveRight(bool extend = false)
    {
        if (!extend && HasSelection)
        {
            _cursor = Selection.Start + Selection.Length;
            _anchor = _cursor;
            return;
        }

        if (_cursor < _text.Length)
        {
            _cursor = NextBoundary(_cursor);
        }

        if (!extend)
        {
            _anchor = _cursor;
        }
    }

    /// <summary>Moves the caret to the start of the previous word.</summary>
    /// <param name="extend">Whether to extend the selection.</param>
    public void MoveWordLeft(bool extend = false) => MoveTo(WordStart(_cursor), extend);

    /// <summary>Moves the caret past the end of the next word.</summary>
    /// <param name="extend">Whether to extend the selection.</param>
    public void MoveWordRight(bool extend = false) => MoveTo(WordEnd(_cursor), extend);

    /// <summary>Moves the caret to the start of its line.</summary>
    /// <param name="extend">Whether to extend the selection.</param>
    public void MoveHome(bool extend = false) => MoveTo(LineStart(_cursor), extend);

    /// <summary>Moves the caret to the end of its line.</summary>
    /// <param name="extend">Whether to extend the selection.</param>
    public void MoveEnd(bool extend = false) => MoveTo(LineEnd(_cursor), extend);

    /// <summary>Moves the caret one line up, keeping its column where the line allows.</summary>
    /// <param name="extend">Whether to extend the selection.</param>
    public void MoveUp(bool extend = false)
    {
        var start = LineStart(_cursor);
        if (start == 0)
        {
            MoveTo(0, extend);
            return;
        }

        var previousEnd = start - 1;
        var previousStart = LineStart(previousEnd);
        var column = _cursor - start;
        MoveTo(Math.Min(previousStart + column, previousEnd), extend);
    }

    /// <summary>Moves the caret one line down, keeping its column where the line allows.</summary>
    /// <param name="extend">Whether to extend the selection.</param>
    public void MoveDown(bool extend = false)
    {
        var end = LineEnd(_cursor);
        if (end >= _text.Length)
        {
            MoveTo(_text.Length, extend);
            return;
        }

        var start = LineStart(_cursor);
        var nextStart = end + 1;
        var nextEnd = LineEnd(nextStart);
        var column = _cursor - start;
        MoveTo(Math.Min(nextStart + column, nextEnd), extend);
    }

    /// <summary>Selects the whole buffer.</summary>
    public void SelectAll()
    {
        _anchor = 0;
        _cursor = _text.Length;
    }

    /// <summary>Undoes the last edit.</summary>
    public void Undo()
    {
        if (_undo.Count == 0)
        {
            return;
        }

        _redo.Push(new Snapshot(_text, _cursor, _anchor));
        Restore(_undo.Pop());
    }

    /// <summary>Redoes the last undone edit.</summary>
    public void Redo()
    {
        if (_redo.Count == 0)
        {
            return;
        }

        _undo.Push(new Snapshot(_text, _cursor, _anchor));
        Restore(_redo.Pop());
    }

    /// <summary>Gets the token the caret is in, from the previous whitespace to the caret.</summary>
    public string CompletionPrefix
    {
        get
        {
            var start = _cursor;
            while (start > 0 && !char.IsWhiteSpace(_text[start - 1]))
            {
                start--;
            }

            return _text[start.._cursor];
        }
    }

    /// <summary>
    /// Asks a completer for candidates for the token under the caret.
    /// </summary>
    /// <param name="completer">The completer, or null for none.</param>
    /// <returns>The candidates; empty when there is no completer or nothing matches.</returns>
    public IReadOnlyList<CompletionItem> Complete(ICompleter? completer) =>
        completer?.Complete(CompletionPrefix) ?? [];

    /// <summary>
    /// Computes the rows a region shows, the caret position inside them and how far the region is scrolled.
    /// </summary>
    /// <param name="width">The region width in cells.</param>
    /// <param name="maxRows">The rows the composer may occupy, 1–7.</param>
    /// <returns>The visible lines and the caret position relative to them.</returns>
    public ComposerLayout Layout(int width, int maxRows = 7)
    {
        var limit = Math.Clamp(maxRows, 1, 7);
        var room = Math.Max(1, width);
        var rows = new List<string>();
        var lineStart = 0;
        var cursorRow = 0;
        var cursorColumn = 0;

        while (true)
        {
            var lineEnd = _text.IndexOf('\n', lineStart);
            if (lineEnd < 0)
            {
                lineEnd = _text.Length;
            }

            var line = _text[lineStart..lineEnd];
            var wrapped = TextWidth.Wrap(line, room);
            var firstRow = rows.Count;
            rows.AddRange(wrapped);

            if (_cursor >= lineStart && _cursor <= lineEnd)
            {
                var prefix = _text[lineStart.._cursor];
                var prefixLines = TextWidth.Wrap(prefix, room);
                cursorRow = firstRow + prefixLines.Count - 1;
                cursorColumn = TextWidth.Measure(prefixLines[^1]);
            }

            if (lineEnd >= _text.Length)
            {
                break;
            }

            lineStart = lineEnd + 1;
        }

        var total = rows.Count;
        var scroll = Math.Clamp(cursorRow - limit + 1, 0, Math.Max(0, total - limit));
        var visible = rows.Skip(scroll).Take(limit).ToArray();

        return new ComposerLayout(visible, cursorRow - scroll, cursorColumn, scroll, total);
    }

    private void MoveTo(int offset, bool extend)
    {
        _cursor = Math.Clamp(offset, 0, _text.Length);
        if (!extend)
        {
            _anchor = _cursor;
        }
    }

    private void PushUndo()
    {
        _undo.Push(new Snapshot(_text, _cursor, _anchor));
        _redo.Clear();
    }

    private void Restore(Snapshot snapshot)
    {
        _text = snapshot.Text;
        _cursor = Math.Min(snapshot.Cursor, _text.Length);
        _anchor = Math.Min(snapshot.Anchor, _text.Length);
    }

    private void ReplaceSelection(string insert)
    {
        var (start, length) = Selection;
        _text = _text.Remove(start, length).Insert(start, insert);
        _cursor = start + insert.Length;
        _anchor = _cursor;
    }

    private int LineStart(int offset) => offset <= 0 ? 0 : _text.LastIndexOf('\n', offset - 1) + 1;

    private int LineEnd(int offset)
    {
        var end = _text.IndexOf('\n', Math.Min(offset, _text.Length));
        return end < 0 ? _text.Length : end;
    }

    private int WordStart(int offset)
    {
        var index = offset;
        while (index > 0 && char.IsWhiteSpace(_text[index - 1]))
        {
            index--;
        }

        while (index > 0 && !char.IsWhiteSpace(_text[index - 1]))
        {
            index--;
        }

        return index;
    }

    private int WordEnd(int offset)
    {
        var index = offset;
        while (index < _text.Length && char.IsWhiteSpace(_text[index]))
        {
            index++;
        }

        while (index < _text.Length && !char.IsWhiteSpace(_text[index]))
        {
            index++;
        }

        return index;
    }

    private int PreviousBoundary(int offset) =>
        offset >= 2 && char.IsLowSurrogate(_text[offset - 1]) && char.IsHighSurrogate(_text[offset - 2])
            ? offset - 2
            : offset - 1;

    private int NextBoundary(int offset) =>
        offset + 1 < _text.Length && char.IsHighSurrogate(_text[offset]) && char.IsLowSurrogate(_text[offset + 1])
            ? offset + 2
            : offset + 1;

    private readonly record struct Snapshot(string Text, int Cursor, int Anchor);
}

/// <summary>
/// What a composer region shows: the visible rows, the caret inside them, and how far it is scrolled.
/// </summary>
/// <param name="Lines">The visible rows, already wrapped.</param>
/// <param name="CursorRow">The caret's row inside <paramref name="Lines"/>.</param>
/// <param name="CursorColumn">The caret's column in cells.</param>
/// <param name="ScrollRow">The first buffer row shown.</param>
/// <param name="TotalRows">How many rows the buffer needs.</param>
public readonly record struct ComposerLayout(
    IReadOnlyList<string> Lines,
    int CursorRow,
    int CursorColumn,
    int ScrollRow,
    int TotalRows);


