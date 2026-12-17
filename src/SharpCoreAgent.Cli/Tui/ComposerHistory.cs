namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// The prompts a session remembers, with the two ways a developer asks for one again.
/// </summary>
/// <remarks>
/// Navigation keeps a draft: pressing Up on a half-typed prompt must not lose it, so the text that was in the
/// composer when browsing started is what Down returns to. A repeated prompt is stored once, because a history
/// full of the same command is not history.
/// </remarks>
public sealed class ComposerHistory
{
    private readonly List<string> _entries = [];
    private readonly int _capacity;
    private int _index = -1;
    private string _draft = string.Empty;

    /// <summary>
    /// Creates a history.
    /// </summary>
    /// <param name="capacity">How many prompts it keeps; the oldest fall off.</param>
    public ComposerHistory(int capacity = 100)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        _capacity = capacity;
    }

    /// <summary>Gets the number of stored prompts.</summary>
    public int Count => _entries.Count;

    /// <summary>
    /// Adds a submitted prompt.
    /// </summary>
    /// <param name="text">The prompt; blank input and an immediate repeat are ignored.</param>
    public void Add(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return;
        }

        if (_entries.Count > 0 && string.Equals(_entries[^1], trimmed, StringComparison.Ordinal))
        {
            return;
        }

        _entries.Add(trimmed);
        if (_entries.Count > _capacity)
        {
            _entries.RemoveAt(0);
        }

        _index = -1;
    }

    /// <summary>
    /// Moves to the previous prompt.
    /// </summary>
    /// <param name="current">What the composer holds now, kept as the draft the first time.</param>
    /// <returns>The prompt to show, or null when there is no history.</returns>
    public string? Previous(string current)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (_entries.Count == 0)
        {
            return null;
        }

        if (_index < 0)
        {
            _draft = current;
            _index = _entries.Count - 1;
            return _entries[_index];
        }

        _index = Math.Max(0, _index - 1);
        return _entries[_index];
    }

    /// <summary>
    /// Moves to the next prompt, or back to the draft past the newest one.
    /// </summary>
    /// <returns>The prompt to show, the draft, or null when browsing never started.</returns>
    public string? Next()
    {
        if (_index < 0)
        {
            return null;
        }

        _index++;
        if (_index >= _entries.Count)
        {
            _index = -1;
            return _draft;
        }

        return _entries[_index];
    }

    /// <summary>Stops browsing, so the next Up starts from the newest prompt again.</summary>
    public void Reset() => _index = -1;

    /// <summary>
    /// Searches the history from the newest prompt backwards.
    /// </summary>
    /// <param name="query">The text to look for, case-insensitive; empty returns the newest prompts.</param>
    /// <param name="limit">The maximum number of matches.</param>
    /// <returns>The matching prompts, newest first.</returns>
    public IReadOnlyList<string> Search(string query, int limit = 20)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        var matches = new List<string>();
        for (var index = _entries.Count - 1; index >= 0 && matches.Count < limit; index--)
        {
            if (query.Length == 0 || _entries[index].Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(_entries[index]);
            }
        }

        return matches;
    }
}
