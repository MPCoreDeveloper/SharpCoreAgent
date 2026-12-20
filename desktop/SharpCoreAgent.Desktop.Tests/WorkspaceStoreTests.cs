using System.IO;
using Xunit;

namespace SharpCoreAgent.Desktop.Tests;

/// <summary>
/// The list the host remembers: which workspaces it has opened, most recent first.
/// </summary>
/// <remarks>
/// The cases that matter are the unhappy ones. A stored path whose directory was deleted must fall out of the list
/// rather than making the next launch refuse to open, remembering the same workspace twice must not duplicate the
/// row, and the list must stop growing — a file that gains a line for ever is a file that eventually holds a
/// thousand dead paths. The first line is also what the single-workspace build wrote, so that file still reads.
/// </remarks>
public sealed class WorkspaceStoreTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "sca-workspace-store-" + Guid.NewGuid().ToString("N"));

    private string Store => Path.Combine(folder, "state", "last-workspace.txt");

    [Fact]
    public void NothingStoredReadsAsNothing() => Assert.Empty(WorkspaceStore.Recent(Store));

    [Fact]
    public void ARememberedWorkspaceComesBack()
    {
        var workspace = Directory.CreateDirectory(Path.Combine(folder, "one")).FullName;

        WorkspaceStore.Remember(Store, workspace);

        Assert.Equal([workspace], WorkspaceStore.Recent(Store));
    }

    [Fact]
    public void RememberingCreatesTheFolderThatHoldsTheFile()
    {
        WorkspaceStore.Remember(Store, folder);

        Assert.True(File.Exists(Store));
    }

    [Fact]
    public void TheMostRecentWorkspaceIsFirst()
    {
        var one = Directory.CreateDirectory(Path.Combine(folder, "one")).FullName;
        var two = Directory.CreateDirectory(Path.Combine(folder, "two")).FullName;

        WorkspaceStore.Remember(Store, one);
        WorkspaceStore.Remember(Store, two);

        Assert.Equal([two, one], WorkspaceStore.Recent(Store));
    }

    [Fact]
    public void RememberingOneTwiceMovesItAndKeepsOneRow()
    {
        var one = Directory.CreateDirectory(Path.Combine(folder, "one")).FullName;
        var two = Directory.CreateDirectory(Path.Combine(folder, "two")).FullName;

        WorkspaceStore.Remember(Store, one);
        WorkspaceStore.Remember(Store, two);
        WorkspaceStore.Remember(Store, one);

        Assert.Equal([one, two], WorkspaceStore.Recent(Store));
    }

    [Fact]
    public void AStoredWorkspaceThatNoLongerExistsFallsOut()
    {
        var one = Directory.CreateDirectory(Path.Combine(folder, "one")).FullName;
        var gone = Path.Combine(folder, "deleted");
        Directory.CreateDirectory(gone);

        WorkspaceStore.Remember(Store, gone);
        WorkspaceStore.Remember(Store, one);
        Directory.Delete(gone);

        Assert.Equal([one], WorkspaceStore.Recent(Store));
    }

    [Fact]
    public void TheListStopsAtItsCapacityAndKeepsTheNewest()
    {
        var made = new List<string>();
        for (var index = 0; index < WorkspaceStore.Capacity + 2; index++)
        {
            var directory = Directory.CreateDirectory(Path.Combine(folder, $"ws{index}")).FullName;
            made.Add(directory);
            WorkspaceStore.Remember(Store, directory);
        }

        var recent = WorkspaceStore.Recent(Store);

        Assert.Equal(WorkspaceStore.Capacity, recent.Count);
        Assert.Equal(made[^1], recent[0]);
        Assert.DoesNotContain(made[0], recent);
    }

    [Fact]
    public void TheSingleWorkspaceFileTheOldBuildWroteStillReads()
    {
        var workspace = Directory.CreateDirectory(Path.Combine(folder, "legacy")).FullName;
        Directory.CreateDirectory(Path.GetDirectoryName(Store)!);
        File.WriteAllText(Store, workspace + Environment.NewLine);

        Assert.Equal([workspace], WorkspaceStore.Recent(Store));
    }

    [Fact]
    public void AnEmptyFileReadsAsNothing()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Store)!);
        File.WriteAllText(Store, "   " + Environment.NewLine + Environment.NewLine);

        Assert.Empty(WorkspaceStore.Recent(Store));
    }

    [Fact]
    public void AFileWithAByteOrderMarkStillReadsItsFirstWorkspace()
    {
        var workspace = Directory.CreateDirectory(Path.Combine(folder, "bom")).FullName;
        Directory.CreateDirectory(Path.GetDirectoryName(Store)!);
        File.WriteAllText(Store, "\uFEFF" + workspace + Environment.NewLine, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        Assert.Equal([workspace], WorkspaceStore.Recent(Store));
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
