using System.Text.Json;
using Xunit;

namespace SharpCoreAgent.Desktop.Tests;

/// <summary>
/// The red and green numbers beside a task: what the session's edits asked for.
/// </summary>
/// <remarks>
/// These are not Cline's numbers, and the code says why: Cline counts its checkpoints, this host counts the frames
/// until P2 gives it snapshots. What the tests pin is that the counting is honest — a content write adds its lines
/// and removes none because the previous file is not in the frame; a replacement removes what it finds; several
/// edits in one call are all counted; and a tool that is not an edit contributes nothing rather than a guess.
/// </remarks>
public sealed class ChangesTests
{
    [Fact]
    public void AWriteCountsItsContentAndClaimsNoRemovals()
    {
        var arguments = Args("""{"path":"src/a.cs","content":"one\ntwo\nthree"}""");

        var change = Changes.Read("write_file", arguments);

        Assert.NotNull(change);
        Assert.Equal(3, change.Added);
        Assert.Equal(0, change.Removed);
        Assert.Equal("src/a.cs", change.Path);
    }

    [Fact]
    public void AReplacementCountsWhatItFindsAndWhatItPutsThere()
    {
        var arguments = Args("""{"path":"src/b.cs","find":"old line\nsecond","replace":"new line"}""");

        var change = Changes.Read("replace_in_file", arguments);

        Assert.NotNull(change);
        Assert.Equal(1, change.Added);
        Assert.Equal(2, change.Removed);
    }

    [Fact]
    public void SeveralEditsInOneCallAreAllCounted()
    {
        var arguments = Args(
            """{"path":"src/c.cs","edits":[{"find":"a","replace":"a\nb"},{"find":"x\ny","replace":""}]}""");

        var change = Changes.Read("replace_in_file", arguments);

        Assert.NotNull(change);
        Assert.Equal(2, change.Added);
        Assert.Equal(3, change.Removed);
    }

    [Fact]
    public void AnEmptyReplacementCountsAsRemovalsOnly()
    {
        var change = Changes.Read("replace_in_file", Args("""{"path":"src/d.cs","find":"a\nb","replace":""}"""));

        Assert.NotNull(change);
        Assert.Equal(0, change.Added);
        Assert.Equal(2, change.Removed);
    }

    [Fact]
    public void AToolThatDoesNotEditCountsNothing()
    {
        Assert.Null(Changes.Read("read_file", Args("""{"path":"src/a.cs"}""")));
        Assert.Null(Changes.Read("run_shell", Args("""{"command":"dotnet build"}""")));
        Assert.Null(Changes.Read(null, Args("{}")));
    }

    [Fact]
    public void AFrameWithoutArgumentsCountsNothingRatherThanThrowing()
    {
        using var document = JsonDocument.Parse("null");

        Assert.Null(Changes.Read("write_file", document.RootElement));
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("one", 1)]
    [InlineData("one\n", 1)]
    [InlineData("one\ntwo", 2)]
    [InlineData("one\ntwo\n", 2)]
    public void LinesCountsAFragmentTheWayAnEditorDoes(string text, int expected) =>
        Assert.Equal(expected, Changes.Lines(text));

    [Fact]
    public void TheTotalKeepsDistinctFilesAndAddsTheLines()
    {
        var total = new ChangeTotal();

        total.Add(Changes.Read("write_file", Args("""{"path":"src/a.cs","content":"one\ntwo"}""")));
        total.Add(Changes.Read("replace_in_file", Args("""{"path":"src/a.cs","find":"one","replace":"1\n2\n3"}""")));
        total.Add(Changes.Read("replace_in_file", Args("""{"path":"src/b.cs","find":"x","replace":"y"}""")));

        Assert.Equal(2, total.Files);
        Assert.Equal(6, total.Added);
        Assert.Equal(2, total.Removed);

        total.Reset();
        Assert.Equal(0, total.Files);
        Assert.Equal(0, total.Added);
    }

    private static JsonElement Args(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
