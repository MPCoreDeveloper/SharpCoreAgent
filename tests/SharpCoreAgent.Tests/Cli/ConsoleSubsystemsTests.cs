using Microsoft.Extensions.DependencyInjection;
using SharpCoreAgent.Application;
using SharpCoreAgent.Cli;
using SharpCoreAgent.Cli.Sessions;
using SharpCoreAgent.Domain;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Errors;
using SharpCoreAgent.Domain.Model;
using SharpCoreAgent.Domain.Sessions;
using SharpCoreAgent.Domain.Tools;
using SharpCoreAgent.Tests.Tools;
using Xunit;

namespace SharpCoreAgent.Tests.Cli;

/// <summary>
/// The three commands that need more than the conversation — <c>/review</c>, <c>/undo</c> and the resume
/// listing — moved out of <c>ChatCommand</c>. Each case reads the writers instead of a console.
/// </summary>
public sealed class ConsoleSubsystemsTests
{
    [Fact]
    public void UndoSaysThereIsNothingToUndo()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var output = new StringWriter();
        using var error = new StringWriter();

        ConsoleSubsystems.Undo(new StubJournal(null), Session(workspace), AnsiTheme.Plain, output, error);

        Assert.Contains("nothing to undo", output.ToString(), StringComparison.Ordinal);
        Assert.Empty(error.ToString());
    }

    [Fact]
    public void UndoNamesWhatItRestoredAndRemovedAndTellsTheNextRequest()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var output = new StringWriter();
        using var error = new StringWriter();
        var session = Session(workspace);
        var journal = new StubJournal(new CheckpointUndo
        {
            HadCheckpoint = true,
            Restored = ["src/Edited.cs"],
            Removed = ["src/Created.cs"],
        });

        ConsoleSubsystems.Undo(journal, session, AnsiTheme.Plain, output, error);

        var text = output.ToString();
        Assert.Contains("restored 1 file(s), removed 1 created file(s)", text, StringComparison.Ordinal);
        Assert.Contains("src/Edited.cs", text, StringComparison.Ordinal);
        Assert.Contains("src/Created.cs", text, StringComparison.Ordinal);
        Assert.Empty(error.ToString());
        Assert.Contains(session.Messages, message => message.Content.Contains("/undo restored", StringComparison.Ordinal));
    }

    [Fact]
    public void UndoReportsWhatItLeftAloneOnTheErrorWriter()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var output = new StringWriter();
        using var error = new StringWriter();
        var journal = new StubJournal(new CheckpointUndo
        {
            HadCheckpoint = true,
            Restored = ["src/Edited.cs"],
            Failures = [new CheckpointFailure("src/Locked.cs", "the file changed after the turn ended")],
        });

        ConsoleSubsystems.Undo(journal, Session(workspace), AnsiTheme.Plain, output, error);

        Assert.Contains("the checkpoint is kept", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("src/Locked.cs", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("changed after the turn ended", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListSessionsSaysThereAreNoneWhenTheDirectoryIsMissing()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var output = new StringWriter();
        using var error = new StringWriter();

        var code = await ConsoleSubsystems.ListSessionsAsync(
            workspace.Root, new StubStore(), output, error, TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Contains("no saved sessions", output.ToString(), StringComparison.Ordinal);
        Assert.Empty(error.ToString());
    }

    [Fact]
    public async Task ListSessionsListsNewestFirstAndCountsThem()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var output = new StringWriter();
        using var error = new StringWriter();
        var directory = Directory.CreateDirectory(Path.Combine(workspace.Root, ".sharpcoreagent", "sessions"));
        await File.WriteAllTextAsync(Path.Combine(directory.FullName, "a.json"), "{}", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(directory.FullName, "b.json"), "{}", TestContext.Current.CancellationToken);
        var store = new StubStore(name => name.EndsWith("b.json", StringComparison.Ordinal)
            ? Snapshot("newer", DateTimeOffset.UnixEpoch.AddDays(2))
            : Snapshot("older", DateTimeOffset.UnixEpoch));

        await ConsoleSubsystems.ListSessionsAsync(
            workspace.Root, store, output, error, TestContext.Current.CancellationToken);

        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var newerLine = Array.FindIndex(lines, line => line.Contains("newer", StringComparison.Ordinal));
        var olderLine = Array.FindIndex(lines, line => line.Contains("older", StringComparison.Ordinal));
        Assert.True(newerLine >= 0 && olderLine >= 0, output.ToString());
        Assert.True(newerLine < olderLine, "the newest session is listed first");
        Assert.Contains("2 saved session(s)", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("--resume", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListSessionsSaysUnreadableForADocumentTheStoreRefuses()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var output = new StringWriter();
        using var error = new StringWriter();
        var directory = Directory.CreateDirectory(Path.Combine(workspace.Root, ".sharpcoreagent", "sessions"));
        await File.WriteAllTextAsync(Path.Combine(directory.FullName, "broken.json"), "not a session", TestContext.Current.CancellationToken);

        await ConsoleSubsystems.ListSessionsAsync(
            workspace.Root,
            new StubStore(_ => throw new SessionFormatException("bad document")),
            output,
            error,
            TestContext.Current.CancellationToken);

        Assert.Contains("unreadable", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("1 saved session(s)", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReviewPutsTheModelAndTheApprovalBackWhenTheTurnCannotRun()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var output = new StringWriter();
        using var error = new StringWriter();
        using var scope = new CancellationScope();
        var session = Session(workspace);
        var cli = CliOptions.Parse(["--reviewer", "deepseek:deepseek-flash"], _ => null);

        // An empty container: the refresh inside the turn fails, which is the "a review that failed is one look,
        // not a mode change" path. What matters is the state afterwards.
        using var provider = new ServiceCollection().BuildServiceProvider();

        await Assert.ThrowsAnyAsync<Exception>(() => ConsoleSubsystems.RunReviewAsync(
            provider,
            cli,
            null!,
            session,
            "/review the diff",
            null!,
            scope,
            AnsiTheme.Plain,
            output,
            error));

        Assert.Contains("review:", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("deepseek:deepseek-flash", error.ToString(), StringComparison.Ordinal);
        Assert.Equal(ApprovalMode.Ask, session.Approval);
        Assert.Equal("deepseek-chat", session.ActiveModel.Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("the diff")]
    public void ReviewPromptCarriesTheFocusWhenThereIsOne(string focus)
    {
        var prompt = ConsoleSubsystems.ReviewPrompt(focus);

        Assert.False(string.IsNullOrWhiteSpace(prompt));
        if (focus.Length == 0)
        {
            Assert.DoesNotContain("Focus:", prompt, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains($"Focus: {focus}", prompt, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ListSessionsSaysThereAreNoneWhenTheDirectoryIsEmpty()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var output = new StringWriter();
        using var error = new StringWriter();
        Directory.CreateDirectory(Path.Combine(workspace.Root, ".sharpcoreagent", "sessions"));

        var code = await ConsoleSubsystems.ListSessionsAsync(
            workspace.Root, new StubStore(), output, error, TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Contains("no saved sessions", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void UndoCapsTheListItPrintsAndSaysHowManyItHid()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var output = new StringWriter();
        using var error = new StringWriter();
        var files = Enumerable.Range(0, 25).Select(index => $"src/File{index}.cs").ToArray();
        var journal = new StubJournal(new CheckpointUndo
        {
            HadCheckpoint = true,
            Restored = files,
            Failures = [.. files.Select(path => new CheckpointFailure(path, "left alone"))],
        });

        ConsoleSubsystems.Undo(journal, Session(workspace), AnsiTheme.Plain, output, error);

        Assert.Contains("more files restored", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("5 more failure(s)", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void UndoCapsTheRemovedListSeparatelyFromTheRestoredOne()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var output = new StringWriter();
        using var error = new StringWriter();
        var journal = new StubJournal(new CheckpointUndo
        {
            HadCheckpoint = true,
            Removed = [.. Enumerable.Range(0, 25).Select(index => $"src/Created{index}.cs")],
        });

        ConsoleSubsystems.Undo(journal, Session(workspace), AnsiTheme.Plain, output, error);

        Assert.Contains("more files removed", output.ToString(), StringComparison.Ordinal);
        Assert.Empty(error.ToString());
    }

    private static AgentSession Session(ToolTestWorkspace workspace) =>
        new(
            Workspace.Create(workspace.Root),
            new ModelDescriptor("deepseek", "deepseek-chat", "DeepSeek Chat"),
            ApprovalMode.Ask);

    private static SessionSnapshot Snapshot(string model, DateTimeOffset updated) =>
        new(
            WorkspaceRoot: ".",
            Provider: "deepseek",
            ModelId: model,
            Approval: ApprovalMode.Ask,
            CreatedAtUtc: updated,
            UpdatedAtUtc: updated,
            Messages: [],
            Usage: []);

    /// <summary>A journal whose answer is whatever the test decided.</summary>
    private sealed class StubJournal(CheckpointUndo? undo) : ITurnCheckpointJournal
    {
        public ITurnCheckpoint BeginTurn() => throw new NotSupportedException("this double only undoes");

        public CheckpointUndo UndoLast() => undo ?? new CheckpointUndo();
    }

    /// <summary>A store that answers with a snapshot, throws, or refuses to be read.</summary>
    private sealed class StubStore(Func<string, SessionSnapshot>? load = null) : ISessionStore
    {
        public Task SaveAsync(SessionSnapshot snapshot, string path, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<SessionSnapshot> LoadAsync(string path, CancellationToken cancellationToken) =>
            Task.FromResult(load is null
                ? throw new SessionFormatException("no reader")
                : load(path));
    }
}