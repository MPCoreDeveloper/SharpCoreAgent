using System.IO;

namespace SharpCoreAgent.Desktop;

/// <summary>
/// Remembers the workspaces the host has opened, most recent first, so it can be started without arguments and
/// can open a second window onto another one.
/// </summary>
/// <remarks>
/// One line per workspace in the per-user application data folder — <c>%LOCALAPPDATA%</c> on Windows, the XDG
/// data directory on Linux, <c>~/Library/Application Support</c> on macOS. No registry, no settings file with keys
/// this build does not read, and nothing inside the workspace: the agent's own <c>.sharpcoreagent</c> belongs to
/// the agent. A stored path that no longer exists is dropped on the next read, because a window that refuses to
/// open because a directory was deleted is worse than one that opens where you are. The first line of the file is
/// also what the oldest version wrote, so an existing single-workspace store keeps working.
/// </remarks>
internal static class WorkspaceStore
{
    /// <summary>How many workspaces are remembered; the oldest falls off the end.</summary>
    internal const int Capacity = 8;

    private const string FolderName = "sharpcoreagent-desktop";
    private const string FileName = "last-workspace.txt";

    /// <summary>Where the list lives for the current user.</summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        FolderName,
        FileName);

    /// <summary>Reads the remembered workspaces that still exist, most recent first.</summary>
    /// <param name="path">The file to read; <see cref="DefaultPath"/> in the running host.</param>
    /// <returns>The workspaces; an empty list when nothing usable is stored.</returns>
    public static IReadOnlyList<string> Recent(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return [];
            }

            var seen = new List<string>();
            foreach (var line in File.ReadAllLines(path))
            {
                // A byte-order mark is not whitespace to Trim, and the first line of a file written by Windows
                // PowerShell carries one; without this the first workspace silently falls out of the list.
                var candidate = line.Trim().TrimStart('\uFEFF');
                if (candidate.Length == 0 || !Directory.Exists(candidate))
                {
                    continue;
                }

                var full = Path.GetFullPath(candidate);
                if (!seen.Any(existing => string.Equals(existing, full, Comparison)))
                {
                    seen.Add(full);
                }
            }

            return seen;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Moves a workspace to the front of the list, keeping at most <see cref="Capacity"/> of them.</summary>
    /// <param name="path">The file to write.</param>
    /// <param name="workspace">The workspace that was just opened.</param>
    public static void Remember(string path, string workspace)
    {
        try
        {
            var full = Path.GetFullPath(workspace);
            var kept = new List<string> { full };
            kept.AddRange(Recent(path).Where(other => !string.Equals(other, full, Comparison)).Take(Capacity - 1));

            var folder = Path.GetDirectoryName(path);
            if (folder is { Length: > 0 })
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllLines(path, kept);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Remembering where you were is a convenience. A read-only profile must not stop the window opening.
        }
    }

    /// <summary>Windows compares paths without case; everything else compares them byte for byte.</summary>
    private static StringComparison Comparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
}

