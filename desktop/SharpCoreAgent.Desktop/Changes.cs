using System.Text.Json;

namespace SharpCoreAgent.Desktop;

/// <summary>How much one tool call changes: lines added, lines removed, and which file.</summary>
/// <param name="Added">Lines the call asks to add.</param>
/// <param name="Removed">Lines the call asks to remove.</param>
/// <param name="Path">The file the call names, or <c>null</c> when it names none.</param>
internal sealed record Change(int Added, int Removed, string? Path);

/// <summary>
/// The red and green numbers beside a task, counted from the edits the session asked for.
/// </summary>
/// <remarks>
/// Cline counts these from its checkpoints — a snapshot of the workspace per task — and this host has no snapshot
/// to count from until P2 (<c>063-approval-ux</c>) lands. What it does have is the edit itself: <c>write_file</c>
/// carries the content it writes and <c>replace_in_file</c> carries the text it finds and the text it puts there, so
/// the number is real for what was asked and honest about its source. A call is counted once: <c>all: true</c>
/// replaces every occurrence, whose multiplicity this frame does not state, and guessing would be worse than
/// undercounting.
/// </remarks>
internal static class Changes
{
    /// <summary>The tools whose arguments say how much they change.</summary>
    private static readonly HashSet<string> Editing = new(StringComparer.Ordinal) { "write_file", "replace_in_file" };

    /// <summary>Reads one <c>tool_started</c> frame's tool and arguments.</summary>
    /// <param name="tool">The tool name the frame named.</param>
    /// <param name="arguments">The frame's <c>arguments</c> element.</param>
    /// <returns>The change, or <c>null</c> when this tool does not edit files.</returns>
    public static Change? Read(string? tool, JsonElement arguments)
    {
        if (tool is null || !Editing.Contains(tool) || arguments.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var path = String(arguments, "path");
        if (tool == "write_file")
        {
            return new Change(Lines(String(arguments, "content")), 0, path);
        }

        var added = Lines(String(arguments, "replace"));
        var removed = Lines(String(arguments, "find"));

        if (arguments.TryGetProperty("edits", out var edits) && edits.ValueKind == JsonValueKind.Array)
        {
            foreach (var edit in edits.EnumerateArray())
            {
                added += Lines(String(edit, "replace"));
                removed += Lines(String(edit, "find"));
            }
        }

        return new Change(added, removed, path);
    }

    /// <summary>Counts the lines in a fragment, where an empty fragment is no lines at all.</summary>
    /// <param name="text">The fragment, or <c>null</c>.</param>
    /// <returns>The number of lines, counting a fragment without a trailing newline as one line.</returns>
    internal static int Lines(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var trimmed = text.EndsWith('\n') ? text[..^1] : text;
        return trimmed.Count(character => character == '\n') + 1;
    }

    private static string? String(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

/// <summary>The running total the header shows: distinct files, lines added, lines removed.</summary>
internal sealed class ChangeTotal
{
    private readonly HashSet<string> files = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the lines the session asked to add.</summary>
    public int Added { get; private set; }

    /// <summary>Gets the lines the session asked to remove.</summary>
    public int Removed { get; private set; }

    /// <summary>Gets how many distinct files the session edited.</summary>
    public int Files => files.Count;

    /// <summary>Adds one change to the total.</summary>
    /// <param name="change">The change, when the frame was an edit.</param>
    public void Add(Change? change)
    {
        if (change is null)
        {
            return;
        }

        Added += change.Added;
        Removed += change.Removed;

        if (change.Path is { Length: > 0 } path)
        {
            files.Add(path);
        }
    }

    /// <summary>Clears the total, for a session that starts over.</summary>
    public void Reset()
    {
        files.Clear();
        Added = 0;
        Removed = 0;
    }
}
