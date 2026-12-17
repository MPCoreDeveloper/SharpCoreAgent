namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// What a key does, named for the action rather than for the key, so a keymap can be edited.
/// </summary>
public enum TuiCommand
{
    /// <summary>Submit the composer.</summary>
    Send,

    /// <summary>Insert a newline in the composer.</summary>
    Newline,

    /// <summary>Switch Plan/Act.</summary>
    ToggleMode,

    /// <summary>Switch auto-approve all.</summary>
    ToggleAutoApprove,

    /// <summary>Abort the running turn.</summary>
    Abort,

    /// <summary>Close the focused dialog, or do nothing when none is open.</summary>
    Dismiss,

    /// <summary>Exit the session.</summary>
    Exit,

    /// <summary>Clear the visible transcript.</summary>
    Clear,

    /// <summary>Open the command palette.</summary>
    Palette,

    /// <summary>Search the composer's history.</summary>
    History,

    /// <summary>Expand or collapse the focused block.</summary>
    Expand,

    /// <summary>Copy the last answer.</summary>
    Copy,

    /// <summary>Scroll the transcript up one line.</summary>
    ScrollUp,

    /// <summary>Scroll the transcript down one line.</summary>
    ScrollDown,

    /// <summary>Scroll the transcript up one page.</summary>
    PageUp,

    /// <summary>Scroll the transcript down one page.</summary>
    PageDown,

    /// <summary>Show help.</summary>
    Help,
}

/// <summary>
/// The chord-to-action table, with the defaults from <c>plan.md</c> §5.4 and a parser for the settings file.
/// </summary>
/// <remarks>
/// Resolution is deliberately context-free: the same table is read by the host, a dialog and the composer,
/// and each decides which commands it accepts. That keeps one binding list instead of three and makes
/// <c>keymap.*</c> a single documented surface.
/// </remarks>
public sealed class KeyMap
{
    private readonly Dictionary<string, TuiCommand> _bindings;

    private KeyMap(Dictionary<string, TuiCommand> bindings) => _bindings = bindings;

    /// <summary>
    /// Gets the defaults: Enter sends, Shift+Enter is a newline, Tab switches mode, Shift+Tab auto-approve.
    /// </summary>
    public static KeyMap Default { get; } = new(new Dictionary<string, TuiCommand>(StringComparer.Ordinal)
    {
        ["Enter"] = TuiCommand.Send,
        ["Shift+Enter"] = TuiCommand.Newline,
        ["Ctrl+Enter"] = TuiCommand.Newline,
        ["Alt+Enter"] = TuiCommand.Newline,
        ["Tab"] = TuiCommand.ToggleMode,
        ["Shift+Tab"] = TuiCommand.ToggleAutoApprove,
        ["Escape"] = TuiCommand.Dismiss,
        ["Ctrl+C"] = TuiCommand.Abort,
        ["Ctrl+D"] = TuiCommand.Exit,
        ["Ctrl+L"] = TuiCommand.Clear,
        ["Ctrl+K"] = TuiCommand.Palette,
        ["Ctrl+R"] = TuiCommand.History,
        ["Ctrl+O"] = TuiCommand.Expand,
        ["Ctrl+Y"] = TuiCommand.Copy,
        ["Up"] = TuiCommand.ScrollUp,
        ["Down"] = TuiCommand.ScrollDown,
        ["PageUp"] = TuiCommand.PageUp,
        ["PageDown"] = TuiCommand.PageDown,
        ["F1"] = TuiCommand.Help,
    });

    /// <summary>Gets every binding, so help and a settings screen can list them.</summary>
    public IReadOnlyDictionary<string, TuiCommand> Bindings => _bindings;

    /// <summary>
    /// Resolves a key to the command it is bound to.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The command, or <see langword="null"/> when nothing is bound.</returns>
    public TuiCommand? Resolve(TerminalKey key) =>
        _bindings.TryGetValue(key.ToChord(), out var command) ? command : null;

    /// <summary>
    /// Applies <c>keymap.&lt;action&gt;=&lt;chord&gt;</c> overrides to the defaults.
    /// </summary>
    /// <param name="overrides">Action names and chords, in the order they were read.</param>
    /// <param name="errors">One line per override that could not be applied.</param>
    /// <returns>A key map with every valid override applied.</returns>
    public static KeyMap Parse(IEnumerable<KeyValuePair<string, string>> overrides, out IReadOnlyList<string> errors)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        var bindings = new Dictionary<string, TuiCommand>(Default._bindings, StringComparer.Ordinal);
        var failures = new List<string>();

        foreach (var (action, chord) in overrides)
        {
            if (!TryParseAction(action, out var command))
            {
                failures.Add($"'{action}' is not a key action; expected one of the {Enum.GetNames<TuiCommand>().Length} documented names.");
                continue;
            }

            if (!TryParseChord(chord, out var canonical))
            {
                failures.Add($"'{chord}' is not a chord; expected modifiers (Ctrl, Alt, Shift) and a key name.");
                continue;
            }

            // One command, one key: rebinding removes the old chord so two keys never claim the same action.
            foreach (var key in bindings.Where(pair => pair.Value == command).Select(pair => pair.Key).ToArray())
            {
                bindings.Remove(key);
            }

            bindings[canonical] = command;
        }

        errors = failures;
        return new KeyMap(bindings);
    }

    /// <summary>
    /// Parses an action name written the way the settings file writes it, such as <c>toggle-mode</c>.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="command">The command when parsing succeeded.</param>
    /// <returns><see langword="true"/> when the text named a command.</returns>
    public static bool TryParseAction(string? text, out TuiCommand command)
    {
        command = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var wanted = text.Replace("-", string.Empty, StringComparison.Ordinal);
        var match = Enum.GetNames<TuiCommand>()
            .FirstOrDefault(name => string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            return false;
        }

        command = Enum.Parse<TuiCommand>(match);
        return true;
    }

    /// <summary>
    /// Parses a chord into its canonical spelling, such as <c>Ctrl+Shift+K</c>.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="canonical">The canonical chord when parsing succeeded.</param>
    /// <returns><see langword="true"/> when the text was a chord this build understands.</returns>
    public static bool TryParseChord(string? text, out string canonical)
    {
        canonical = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        var control = false;
        var alt = false;
        var shift = false;
        var key = string.Empty;

        foreach (var part in parts)
        {
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase))
            {
                control = true;
            }
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                alt = true;
            }
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                shift = true;
            }
            else if (key.Length == 0)
            {
                key = part;
            }
            else
            {
                return false;
            }
        }

        var name = key.Length == 0 ? null : NormalizeKey(key);
        if (name is null)
        {
            return false;
        }

        canonical = string.Concat(
            control ? "Ctrl+" : string.Empty,
            alt ? "Alt+" : string.Empty,
            shift ? "Shift+" : string.Empty,
            name);
        return true;
    }

    private static string? NormalizeKey(string key)
    {
        if (key.Length == 1 && char.IsLetterOrDigit(key[0]))
        {
            return char.ToUpperInvariant(key[0]).ToString();
        }

        string[] named =
        [
            "Enter", "Tab", "Escape", "Backspace", "Delete", "Insert",
            "Up", "Down", "Left", "Right", "Home", "End", "PageUp", "PageDown",
        ];

        var candidate = named.FirstOrDefault(name =>
            string.Equals(name, key, StringComparison.OrdinalIgnoreCase));
        if (candidate is not null)
        {
            return candidate;
        }

        if (key.Length is 2 or 3
            && (key[0] is 'F' or 'f')
            && int.TryParse(key.AsSpan(1), out var number)
            && number is >= 1 and <= 24)
        {
            return $"F{number}";
        }

        return null;
    }
}

