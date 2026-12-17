using SharpCoreAgent.Application;
using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Domain;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Model;
using SharpCoreAgent.Tests.Support;
using SharpCoreAgent.Tests.Tools;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The session-scoped commands, answered into the transcript: the same numbers the console prints, in the same
/// place the conversation lives.
/// </summary>
public sealed class TuiSessionActionsTests
{
    [Fact]
    public async Task UsageSaysSoWhenNothingHasRun()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (session, transcript) = Session(workspace.Root);

        await Actions(session, transcript).RunAsync(TuiCommandKind.Usage, string.Empty, CancellationToken.None);

        Assert.Contains(transcript.Snapshot(), item =>
            item is NoticeItem notice && notice.Text.Contains("no usage", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UsageAndCostReportWhatTheSessionSpent()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (session, transcript) = Session(workspace.Root);
        session.RecordUsage("deepseek:deepseek-chat", new TokenUsage(1_000, 500));
        var actions = Actions(session, transcript);

        await actions.RunAsync(TuiCommandKind.Usage, string.Empty, CancellationToken.None);
        await actions.RunAsync(TuiCommandKind.Cost, string.Empty, CancellationToken.None);

        var notices = transcript.Snapshot().OfType<NoticeItem>().Select(notice => notice.Text).ToArray();
        Assert.Contains(notices, text => text.Contains("deepseek:deepseek-chat", StringComparison.Ordinal));
        Assert.Contains(notices, text => text.StartsWith("total:", StringComparison.Ordinal));
        Assert.Contains(notices, text => text.Contains("prices as of", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BudgetShowsSetsRaisesAndExplains()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (session, transcript) = Session(workspace.Root);
        var actions = Actions(session, transcript);

        await actions.RunAsync(TuiCommandKind.Budget, string.Empty, CancellationToken.None);
        await actions.RunAsync(TuiCommandKind.Budget, "1000", CancellationToken.None);
        Assert.Equal(1_000, session.MaxTotalTokens);

        await actions.RunAsync(TuiCommandKind.Budget, "+500", CancellationToken.None);
        Assert.Equal(1_500, session.MaxTotalTokens);

        await actions.RunAsync(TuiCommandKind.Budget, "unlimited", CancellationToken.None);
        Assert.Equal(long.MaxValue, session.MaxTotalTokens);

        await actions.RunAsync(TuiCommandKind.Budget, "lots", CancellationToken.None);
        Assert.Contains(transcript.Snapshot(), item =>
            item is NoticeItem notice && notice.Text.Contains("usage:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ModelReportsSwitchesAndRefusesNonsense()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (session, transcript) = Session(workspace.Root);
        var actions = Actions(session, transcript);

        await actions.RunAsync(TuiCommandKind.Model, string.Empty, CancellationToken.None);
        Assert.Contains("deepseek", session.ActiveModel.Provider, StringComparison.Ordinal);

        await actions.RunAsync(TuiCommandKind.Model, "deepseek:deepseek-reasoner", CancellationToken.None);
        Assert.Equal("deepseek-reasoner", session.ActiveModel.Id);

        await actions.RunAsync(TuiCommandKind.Model, "not-a-model", CancellationToken.None);
        Assert.Contains(transcript.Snapshot(), item =>
            item is NoticeItem notice && notice.Text.Contains("unknown model", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RolesListsEveryRoleTheCliKnows()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (session, transcript) = Session(workspace.Root);

        await Actions(session, transcript).RunAsync(TuiCommandKind.Roles, string.Empty, CancellationToken.None);

        Assert.Equal(AgentRoles.All.Count, transcript.Snapshot().OfType<NoticeItem>().Count());
    }

    [Fact]
    public async Task SessionAndRootsAnswerFromWhatTheRunHas()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (session, transcript) = Session(workspace.Root);
        var actions = Actions(session, transcript, path: "C:\\work\\session.json");

        await actions.RunAsync(TuiCommandKind.Session, string.Empty, CancellationToken.None);
        await actions.RunAsync(TuiCommandKind.Roots, string.Empty, CancellationToken.None);

        var notices = transcript.Snapshot().OfType<NoticeItem>().Select(notice => notice.Text).ToArray();
        Assert.Contains("session: C:\\work\\session.json", notices);
        Assert.Contains(notices, text => text.Contains(workspace.Root, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task FilesSaysWhenNoTurnHasRunAndWhenNothingChanged()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (session, transcript) = Session(workspace.Root);

        await Actions(session, transcript).RunAsync(TuiCommandKind.Files, string.Empty, CancellationToken.None);
        Assert.Contains(transcript.Snapshot(), item =>
            item is NoticeItem notice && notice.Text.Contains("no turn", StringComparison.Ordinal));

        var report = new AgentReport { Outcome = AgentOutcome.Completed, ModelId = "deepseek:deepseek-chat" };
        await Actions(session, transcript, lastReport: () => report)
            .RunAsync(TuiCommandKind.Files, string.Empty, CancellationToken.None);

        Assert.Contains(transcript.Snapshot(), item =>
            item is NoticeItem notice && notice.Text.Contains("changed no files", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ReviewAndUndoSayWhereTheyStillRun()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (session, transcript) = Session(workspace.Root);

        var actions = Actions(session, transcript);
        await actions.RunAsync(TuiCommandKind.Review, string.Empty, CancellationToken.None);
        await actions.RunAsync(TuiCommandKind.Undo, string.Empty, CancellationToken.None);

        Assert.Contains(transcript.Snapshot(), item =>
            item is NoticeItem notice && notice.Text.Contains("console surface", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CompactSaysWhenThereIsNothingToDoAndSessionRespectsTheSwitch()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (session, transcript) = Session(workspace.Root);
        var actions = Actions(session, transcript);

        await actions.RunAsync(TuiCommandKind.Compact, string.Empty, CancellationToken.None);
        Assert.Contains(transcript.Snapshot(), item =>
            item is NoticeItem notice && notice.Text.Contains("compact", StringComparison.Ordinal));

        var off = CliOptions.Parse(["--no-session"], _ => null);
        await new TuiSessionActions(session, off, "session.json", transcript)
            .RunAsync(TuiCommandKind.Session, string.Empty, CancellationToken.None);

        Assert.Contains(transcript.Snapshot(), item =>
            item is NoticeItem notice && notice.Text.Contains("off", StringComparison.Ordinal));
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
        string path = "session.json",
        Func<AgentReport?>? lastReport = null) =>
        new(session, CliOptions.Parse([], _ => null), path, transcript, lastReport);
}
