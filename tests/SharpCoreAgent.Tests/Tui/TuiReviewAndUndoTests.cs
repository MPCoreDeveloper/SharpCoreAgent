using SharpCoreAgent.Application;
using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Domain;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Model;
using SharpCoreAgent.Domain.Tools;
using SharpCoreAgent.Tests.Tools;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The two commands that needed the most from the session: a read-only reviewer turn, and the checkpoint
/// journal. Both are faked here, which is the point of the ports.
/// </summary>
public sealed class TuiReviewAndUndoTests
{
    [Fact]
    public async Task UndoRestoresListsAndNamesFailures()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (session, transcript) = Session(workspace.Root);
        var journal = new FakeJournal(new CheckpointUndo
        {
            HadCheckpoint = true,
            Restored = ["src/a.cs", "src/b.cs"],
            Removed = ["src/c.cs"],
            Failures = [new CheckpointFailure("src/d.cs", "locked")],
        });

        await Actions(session, transcript, journal).RunAsync(TuiCommandKind.Undo, string.Empty, CancellationToken.None);

        var notices = transcript.Snapshot().OfType<NoticeItem>().Select(notice => notice.Text).ToArray();
        Assert.Contains(notices, text => text.Contains("restored 2 file(s)", StringComparison.Ordinal));
        Assert.Contains(notices, text => text.Contains("left alone", StringComparison.Ordinal));
        Assert.Contains("  restored src/a.cs", notices);
        Assert.Contains("  removed  src/c.cs", notices);
    }

    [Fact]
    public async Task UndoSaysWhenThereIsNothingToUndo()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (session, transcript) = Session(workspace.Root);
        var journal = new FakeJournal(new CheckpointUndo { HadCheckpoint = false });

        await Actions(session, transcript, journal).RunAsync(TuiCommandKind.Undo, string.Empty, CancellationToken.None);

        Assert.Contains(transcript.Snapshot(), item =>
            item is NoticeItem notice && notice.Text.Contains("nothing to undo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UndoStopsListingAfterTwentyPaths()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (session, transcript) = Session(workspace.Root);
        var journal = new FakeJournal(new CheckpointUndo
        {
            HadCheckpoint = true,
            Restored = [.. Enumerable.Range(0, 25).Select(index => $"src/file{index}.cs")],
        });

        await Actions(session, transcript, journal).RunAsync(TuiCommandKind.Undo, string.Empty, CancellationToken.None);

        Assert.Contains(transcript.Snapshot(), item =>
            item is NoticeItem notice && notice.Text.Contains("more files restored", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ReviewRunsReadOnlyOnTheReviewerAndRestoresEverything()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (session, transcript) = Session(workspace.Root);
        var reviewerModel = new ModelDescriptor("deepseek", "deepseek-reasoner", "DeepSeek Reasoner");
        ApprovalMode? approvalDuring = null;
        ModelDescriptor? modelDuring = null;
        string? prompt = null;

        var reviewer = new TuiReviewer(session, reviewerModel, (text, _, _) =>
        {
            prompt = text;
            approvalDuring = session.Approval;
            modelDuring = session.ActiveModel;
            return ValueTask.FromResult(new AgentReport
            {
                Outcome = AgentOutcome.Completed,
                ModelId = reviewerModel.QualifiedName,
            });
        });

        await Actions(session, transcript, reviewer: reviewer)
            .RunAsync(TuiCommandKind.Review, "the parser", CancellationToken.None);

        Assert.Equal(ApprovalMode.ReadOnly, approvalDuring);
        Assert.Equal(reviewerModel, modelDuring);
        Assert.Contains("Focus: the parser", prompt, StringComparison.Ordinal);
        Assert.Equal(ApprovalMode.Ask, session.Approval);
        Assert.Equal("deepseek-chat", session.ActiveModel.Id);

        var notices = transcript.Snapshot().OfType<NoticeItem>().Select(notice => notice.Text).ToArray();
        Assert.Contains(notices, text => text.StartsWith("review: ", StringComparison.Ordinal));
        Assert.Contains(notices, text => text.Contains("review finished: Completed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ACancelledReviewLeavesTheSessionAsItWas()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (session, transcript) = Session(workspace.Root);
        var reviewer = new TuiReviewer(session, null, (_, _, token) => throw new OperationCanceledException(token));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Actions(session, transcript, reviewer: reviewer)
            .RunAsync(TuiCommandKind.Review, string.Empty, cancellation.Token);

        Assert.Equal(ApprovalMode.Ask, session.Approval);
        Assert.Contains(transcript.Snapshot(), item =>
            item is NoticeItem notice && notice.Text.Contains("review cancelled", StringComparison.Ordinal));
    }

    private static (AgentSession Session, TranscriptBuilder Transcript) Session(string root)
    {
        var session = new AgentSession(
            Workspace.Create(root),
            new ModelDescriptor("deepseek", "deepseek-chat", "DeepSeek Chat"),
            ApprovalMode.Ask);
        return (session, new TranscriptBuilder());
    }

    private static TuiSessionActions Actions(
        AgentSession session,
        TranscriptBuilder transcript,
        ITurnCheckpointJournal? journal = null,
        TuiReviewer? reviewer = null) =>
        new(session, CliOptions.Parse([], _ => null), "session.json", transcript, checkpoints: journal, reviewer: reviewer);

    private sealed class FakeJournal(CheckpointUndo undo) : ITurnCheckpointJournal
    {
        public ITurnCheckpoint BeginTurn() => throw new NotSupportedException("the test only reads history");

        public CheckpointUndo UndoLast() => undo;
    }
}
