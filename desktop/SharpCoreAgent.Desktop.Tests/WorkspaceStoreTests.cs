using System.IO;
using Xunit;

namespace SharpCoreAgent.Desktop.Tests;

/// <summary>
/// The one line the host remembers: where the last window was opened.
/// </summary>
/// <remarks>
/// The cases that matter are the unhappy ones. A stored path whose directory was deleted must read as "nothing
/// stored" rather than making the next launch refuse to open, and a profile that cannot be written must not stop
/// the window at all — remembering where you were is a convenience, not a precondition.
/// </remarks>
public sealed class WorkspaceStoreTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "sca-workspace-store-" + Guid.NewGuid().ToString("N"));

    private string Store => Path.Combine(folder, "state", "last-workspace.txt");

    [Fact]
    public void NothingStoredReadsAsNothing() => Assert.Null(WorkspaceStore.Read(Store));

    [Fact]
    public void AStoredWorkspaceComesBack()
    {
        var workspace = Directory.CreateDirectory(Path.Combine(folder, "ws")).FullName;

        WorkspaceStore.Write(Store, workspace);

        Assert.Equal(workspace, WorkspaceStore.Read(Store));
    }

    [Fact]
    public void WritingCreatesTheFolderThatHoldsTheFile()
    {
        WorkspaceStore.Write(Store, folder);

        Assert.True(File.Exists(Store));
    }

    [Fact]
    public void AStoredWorkspaceThatNoLongerExistsReadsAsNothing()
    {
        var gone = Path.Combine(folder, "deleted");
        WorkspaceStore.Write(Store, gone);

        Assert.False(Directory.Exists(gone));
        Assert.Null(WorkspaceStore.Read(Store));
    }

    [Fact]
    public void AnEmptyFileReadsAsNothing()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Store)!);
        File.WriteAllText(Store, "   " + Environment.NewLine);

        Assert.Null(WorkspaceStore.Read(Store));
    }

    [Fact]
    public void TheDefaultPathIsPerUserAndNotInTheWorkspace()
    {
        Assert.Contains("sharpcoreagent-desktop", WorkspaceStore.DefaultPath, StringComparison.Ordinal);
        Assert.EndsWith("last-workspace.txt", WorkspaceStore.DefaultPath, StringComparison.Ordinal);
        Assert.False(
            WorkspaceStore.DefaultPath.StartsWith(Directory.GetCurrentDirectory(), StringComparison.OrdinalIgnoreCase));
    }

    public void Dispose()
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
