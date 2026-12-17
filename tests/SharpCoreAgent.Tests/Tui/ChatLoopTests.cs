using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Domain.Agents;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The loop is what a keystroke means; these cases press keys instead of looking at pixels.
/// </summary>
public sealed class ChatLoopTests
{
    [Fact]
    public async Task EveryEventReachesTheTranscript()
    {
        var builder = new TranscriptBuilder();
        IAgentObserver observer = new TuiObserver(builder);

        await observer.OnEventAsync(new TurnStarted("demo"), CancellationToken.None);
        await observer.OnEventAsync(new AgentTextDelta("hello"), CancellationToken.None);

        Assert.Contains(builder.Snapshot(), item => item is AssistantTextItem text && text.Text == "hello");
    }

    [Fact]
    public async Task MarkCleanOnAQuietTranscriptSaysNothingChanged()
    {
        var observer = new TuiObserver(new TranscriptBuilder());
        await observer.OnEventAsync(new AgentTextDelta("hi"), CancellationToken.None);
        observer.MarkClean();

        Assert.False(observer.IsDirty);

        await observer.OnEventAsync(new AgentTextDelta("!"), CancellationToken.None);
        Assert.True(observer.IsDirty);
    }

    [Fact]
    public async Task AnEventTheSurfaceDoesNotKnowIsIgnoredRatherThanFatal()
    {
        var observer = new TuiObserver(new TranscriptBuilder());

        await observer.OnEventAsync(new FutureEvent(), CancellationToken.None);

        Assert.Equal(0, observer.Count);
    }

    [Fact]
    public void TheHelpTextIsGeneratedFromTheRegistry()
    {
        var registry = TuiCommandRegistry.Default;

        var help = registry.HelpText();

        foreach (var command in registry.Commands)
        {
            Assert.Contains(command.Name, help, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EveryShippedCommandIsAlsoInTheConsoleHelp()
    {
        // Two surfaces, one list: a command that exists only in the TUI is a command a console user cannot
        // discover, and the reverse is a palette entry that does nothing.
        foreach (var command in TuiCommandRegistry.Default.Commands)
        {
            Assert.Contains(command.Name, HelpText.ChatCommands, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ParsingSplitsTheNameFromItsArgument()
    {
        var registry = TuiCommandRegistry.Default;

        Assert.True(registry.TryParse("  /mode plan  ", out var command, out var argument));
        Assert.Equal(TuiCommandKind.Mode, command?.Kind);
        Assert.Equal("plan", argument);

        Assert.False(registry.TryParse("hello there", out _, out _));
        Assert.False(registry.TryParse("/nope", out _, out _));
    }

    [Fact]
    public async Task EveryCommandInTheRegistryReachesTheHandler()
    {
        var seen = new List<TuiCommandKind>();
        var actions = new RecordingActions(seen);

        foreach (var command in TuiCommandRegistry.Default.Commands)
        {
            Assert.True(await TuiCommandRegistry.Default.TryExecuteAsync(command.Name, actions, CancellationToken.None));
        }

        Assert.Equal(
            TuiCommandRegistry.Default.Commands.Select(command => command.Kind),
            seen);
    }

    [Fact]
    public async Task APromptBecomesAUserItemAndOneTurn()
    {
        var runner = new ScriptedRunner();
        var loop = Loop(runner);

        var result = await loop.SubmitAsync("  fix the tests ", CancellationToken.None);

        Assert.Equal(ChatTurnStatus.Completed, result?.Status);
        Assert.Equal(["fix the tests"], runner.Prompts);
        Assert.Contains(loop.Transcript.Snapshot(), item => item is UserMessageItem user && user.Text == "fix the tests");
    }

    [Fact]
    public async Task AnUnknownSlashLineIsAPromptRatherThanASilentNothing()
    {
        var runner = new ScriptedRunner();

        await Loop(runner).SubmitAsync("/missing", CancellationToken.None);

        Assert.Equal(["/missing"], runner.Prompts);
    }

    [Fact]
    public async Task AbortingStopsTheTurnAndLeavesTheSessionOpen()
    {
        var entered = new TaskCompletionSource();
        var runner = new ScriptedRunner
        {
            OnRun = async (_, token) =>
            {
                entered.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
                return new ChatTurnResult(ChatTurnStatus.Completed);
            },
        };
        var loop = Loop(runner);

        var turn = loop.SubmitAsync("long answer", CancellationToken.None);
        await entered.Task;
        Assert.True(loop.IsRunning);

        loop.Abort();
        var result = await turn;

        Assert.Equal(ChatTurnStatus.Aborted, result?.Status);
        Assert.False(loop.IsRunning);
        Assert.Contains(loop.Transcript.Snapshot(), item => item is NoticeItem notice && notice.Text.Contains("still open", StringComparison.Ordinal));

        runner.OnRun = null;
        var next = await loop.SubmitAsync("after the abort", CancellationToken.None);
        Assert.Equal(ChatTurnStatus.Completed, next?.Status);
    }

    [Fact]
    public async Task ABudgetPauseIsNotAFailureAndContinueResumes()
    {
        var runner = new ScriptedRunner
        {
            OnRun = (_, _) => ValueTask.FromResult(new ChatTurnResult(ChatTurnStatus.BudgetExhausted)),
        };
        var loop = Loop(runner);

        await loop.SubmitAsync("too big", CancellationToken.None);

        Assert.True(loop.PausedForBudget);
        Assert.Contains(loop.Transcript.Snapshot(), item => item is NoticeItem notice && notice.Kind == NoticeKind.Truncated);

        runner.OnRun = null;
        await loop.SubmitAsync("/continue", CancellationToken.None);

        Assert.False(loop.PausedForBudget);
        Assert.Equal(TuiChatLoop.ContinuePrompt, runner.Prompts[^1]);
    }

    [Fact]
    public async Task AFailedTurnIsAnErrorAndDoesNotPause()
    {
        var runner = new ScriptedRunner
        {
            OnRun = (_, _) => ValueTask.FromResult(new ChatTurnResult(ChatTurnStatus.Failed, "provider said no")),
        };
        var loop = Loop(runner);

        await loop.SubmitAsync("question", CancellationToken.None);

        Assert.False(loop.PausedForBudget);
        Assert.Contains(loop.Transcript.Snapshot(), item => item is ErrorItem error && error.Text == "provider said no");
    }

    [Fact]
    public void TabFlipsModeAndShiftTabCyclesApproval()
    {
        var loop = Loop(new ScriptedRunner());

        loop.ToggleMode();
        Assert.Equal(AgentMode.Plan, loop.Mode);
        loop.ToggleMode();
        Assert.Equal(AgentMode.Act, loop.Mode);

        loop.ToggleApproval();
        Assert.Equal(ApprovalMode.AllowAll, loop.Approval);
        loop.ToggleApproval();
        Assert.Equal(ApprovalMode.ReadOnly, loop.Approval);
        loop.ToggleApproval();
        Assert.Equal(ApprovalMode.Ask, loop.Approval);
    }

    [Fact]
    public async Task ModeAndApprovalCommandsTakeTheirArgument()
    {
        var loop = Loop(new ScriptedRunner());

        await loop.RunAsync(TuiCommandKind.Mode, "plan", CancellationToken.None);
        await loop.RunAsync(TuiCommandKind.Approval, "read-only", CancellationToken.None);

        Assert.Equal(AgentMode.Plan, loop.Mode);
        Assert.Equal(ApprovalMode.ReadOnly, loop.Approval);
    }

    [Fact]
    public void CtrlDExitsOnlyFromAnEmptyComposerAndNoRunningTurn()
    {
        var loop = Loop(new ScriptedRunner());

        Assert.True(loop.CanExitOnCtrlD(composerEmpty: true));
        Assert.False(loop.CanExitOnCtrlD(composerEmpty: false));
    }

    [Fact]
    public async Task EveryCommandTheLoopOwnsDoesItsJob()
    {
        var loop = Loop(new ScriptedRunner());

        await loop.SubmitAsync("/help", CancellationToken.None);
        Assert.Contains(loop.Transcript.Snapshot(), item =>
            item is NoticeItem notice && notice.Text.Contains("/theme", StringComparison.Ordinal));

        await loop.SubmitAsync("/mode", CancellationToken.None);
        Assert.Equal(AgentMode.Plan, loop.Mode);
        await loop.SubmitAsync("/mode act", CancellationToken.None);
        Assert.Equal(AgentMode.Act, loop.Mode);

        await loop.SubmitAsync("/approval", CancellationToken.None);
        Assert.Equal(ApprovalMode.AllowAll, loop.Approval);
        await loop.SubmitAsync("/approval read-only", CancellationToken.None);
        Assert.Equal(ApprovalMode.ReadOnly, loop.Approval);
        await loop.SubmitAsync("/approval ask", CancellationToken.None);
        Assert.Equal(ApprovalMode.Ask, loop.Approval);

        await loop.SubmitAsync("/roles", CancellationToken.None);
        Assert.Contains(loop.Transcript.Snapshot(), item =>
            item is NoticeItem notice && notice.Text.Contains("not wired", StringComparison.Ordinal));

        await loop.SubmitAsync("/exit", CancellationToken.None);
        Assert.True(loop.Exited);

        // A session that has exited ignores what is typed after it, so a stray keystroke cannot start a turn.
        Assert.Null(await loop.SubmitAsync("after exit", CancellationToken.None));
    }

    [Fact]
    public async Task ASessionIgnoresASecondSubmitWhileATurnRuns()
    {
        var entered = new TaskCompletionSource();
        var runner = new ScriptedRunner
        {
            OnRun = async (_, token) =>
            {
                entered.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
                return new ChatTurnResult(ChatTurnStatus.Completed);
            },
        };
        var loop = Loop(runner);

        var turn = loop.SubmitAsync("first", CancellationToken.None);
        await entered.Task;
        Assert.Null(await loop.SubmitAsync("second", CancellationToken.None));

        loop.Abort();
        await turn;
        Assert.Single(runner.Prompts);
    }

    private static TuiChatLoop Loop(ScriptedRunner runner) =>
        new(new TuiObserver(new TranscriptBuilder()), runner);

    private sealed record FutureEvent : AgentEvent;

    private sealed class RecordingActions(List<TuiCommandKind> seen) : ITuiActions
    {
        public ValueTask RunAsync(TuiCommandKind kind, string argument, CancellationToken cancellationToken)
        {
            seen.Add(kind);
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>
/// A turn runner the tests script: it records prompts and answers with what the case needs.
/// </summary>
internal sealed class ScriptedRunner : IChatTurnRunner
{
    public List<string> Prompts { get; } = [];

    public Func<string, CancellationToken, ValueTask<ChatTurnResult>>? OnRun { get; set; }

    public ValueTask<ChatTurnResult> RunAsync(
        string prompt,
        IAgentObserver observer,
        CancellationToken cancellationToken)
    {
        Prompts.Add(prompt);
        return OnRun is null
            ? ValueTask.FromResult(new ChatTurnResult(ChatTurnStatus.Completed))
            : OnRun(prompt, cancellationToken);
    }
}
