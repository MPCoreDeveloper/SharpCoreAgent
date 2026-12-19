using System.IO;

namespace SharpCoreAgent.Desktop;

/// <summary>
/// Remembers the workspace the last window opened, so the host can be started without arguments.
/// </summary>
/// <remarks>
/// One line in the per-user application data folder — <c>%LOCALAPPDATA%</c> on Windows, the XDG data directory on
/// Linux, <c>~/Library/Application Support</c> on macOS — and nothing else. No registry, no settings file with
/// keys this build does not read, and no state inside the workspace: the agent's own <c>.sharpcoreagent</c>
/// folder belongs to the agent. A stored path that no longer exists reads as "nothing stored", because a window
/// that refuses to open because a directory was deleted is worse than one that opens where you are.
/// </remarks>
internal static class WorkspaceStore
{
    private const string FolderName = "sharpcoreagent-desktop";
    private const string FileName = "last-workspace.txt";

    /// <summary>Where the path lives for the current user.</summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        FolderName,
        FileName);

    /// <summary>Reads the stored workspace, if it is still a directory.</summary>
    /// <param name="path">The file to read; <see cref="DefaultPath"/> in the running host.</param>
    /// <returns>The workspace, or <c>null</c> when nothing usable is stored.</returns>
    public static string? Read(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var stored = File.ReadAllText(path).Trim();
            return stored.Length > 0 && Directory.Exists(stored) ? stored : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Stores the workspace, creating the folder that holds the file when it is not there yet.</summary>
    /// <param name="path">The file to write.</param>
    /// <param name="workspace">The workspace to remember.</param>
    public static void Write(string path, string workspace)
    {
        try
        {
            var folder = Path.GetDirectoryName(path);
            if (folder is { Length: > 0 })
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllText(path, workspace);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Remembering where you were is a convenience. A read-only profile must not stop the window opening.
        }
    }
}
