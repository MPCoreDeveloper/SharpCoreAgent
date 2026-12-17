namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// Reads the key map a <c>--keymap</c> flag names.
/// </summary>
/// <remarks>
/// A key map is a convenience, so a broken one must not cost the session: the errors are printed and the
/// shipped map stays in force, which is the same fail-open rule the settings file follows. The format is one
/// <c>action = chord</c> per line, as the settings file writes it with <c>#</c> comments, and it is parsed by <see cref="KeyMap.Parse"/>, so a
/// bad action and a bad chord are reported by the code that owns the vocabulary rather than by a second copy
/// of it here.
/// </remarks>
internal static class TuiKeyMapFile
{
    /// <summary>
    /// Loads a key map.
    /// </summary>
    /// <param name="path">The file, or null for the shipped map.</param>
    /// <param name="error">Where a bad line is reported.</param>
    /// <returns>The map; the shipped one when no file was named or the file cannot be used.</returns>
    public static KeyMap Load(string? path, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return KeyMap.Default;
        }

        try
        {
            var overrides = File.ReadAllLines(path)
                .Select(line => line.Trim())
                .Where(line => line.Length > 0 && !line.StartsWith('#'))
                .Select(line => line.Split('=', 2, StringSplitOptions.TrimEntries))
                .Where(parts => parts.Length == 2)
                .Select(parts => KeyValuePair.Create(parts[0], parts[1]))
                .ToArray();

            var map = KeyMap.Parse(overrides, out var errors);
            foreach (var message in errors)
            {
                error.WriteLine($"warning: keymap: {message}");
            }

            return map;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"warning: keymap '{path}' could not be read: {ex.Message}");
            return KeyMap.Default;
        }
    }
}
