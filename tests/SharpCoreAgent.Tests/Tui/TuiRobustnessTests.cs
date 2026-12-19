using System.Text;
using SharpCoreAgent.Application;
using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Model;
using SharpCoreAgent.Tests.Support;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// T055's robustness cases: the three places Ctrl+C has to work, the terminal restoring itself after an
/// exception, and a hundred thousand tokens against a capped transcript.
/// </summary>
public sealed class TuiRobustnessTests
{
    [Fact]
    public async Task CtrlCClosesADialogThatEscCannot()
    {
        var shell = Shell(Idle());

        await shell.HandleAsync(Ctrl('k'), TestContext.Current.CancellationToken);
        Assert.True(shell.Dialogs.IsOpen);

        var action = await shell.HandleAsync(Ctrl('c'), TestContext.Current.CancellationToken);

        Assert.False(shell.Dialogs.IsOpen);
        Assert.Equal(ShellAction.Repaint, action);
    }

    [Fact]
    public async Task AnExceptionWhileTheTerminalOwnsItStillRestoresIt()
    {
        var terminal = new ThrowingTerminal();

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await TuiChatCommand.RunAsync(terminal, Observer(), Shell(Idle()), TestContext.Current.CancellationToken));

        Assert.False(terminal.Inner.AlternateScreen);
        Assert.Contains("\u001b[?1049l", terminal.Inner.Output, StringComparison.Ordinal);
        Assert.Contains("\u001b[?25h", terminal.Inner.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CtrlCDuringStreamingKeepsTheTurnStoppableWithADialogOpen()
    {
        var entered = new TaskCompletionSource();
        var loop = new TuiChatLoop(new TuiObserver(new TranscriptBuilder()), new BlockingRunner(entered));
        var shell = Shell(loop);

        var turn = loop.SubmitAsync("a very long answer", TestContext.Current.CancellationToken);
        await entered.Task;
        await shell.HandleAsync(Ctrl('k'), TestContext.Current.CancellationToken);
        Assert.True(shell.Dialogs.IsOpen);

        await shell.HandleAsync(Ctrl('c'), TestContext.Current.CancellationToken);

        Assert.False(shell.Dialogs.IsOpen);
        Assert.Equal(ChatTurnStatus.Aborted, (await turn)?.Status);
        Assert.False(loop.IsRunning);
    }

    [Fact]
    public async Task AHundredThousandTokensKeepTheTranscriptCappedAndTheGrowthBounded()
    {
        var builder = new TranscriptBuilder();

        // A hundred thousand tokens across 2 500 answers, three items each: more than the cap keeps, so the trim
        // has to run for the counts below to come out where they do.
        var report = new AgentReport { Outcome = AgentOutcome.Completed, ModelId = "demo:demo-scripted" };
        for (var turn = 0; turn < 2_500; turn++)
        {
            await builder.OnEventAsync(new AgentThinkingDelta($"thinking {turn}\n"), TestContext.Current.CancellationToken);
            for (var token = 0; token < 40; token++)
            {
                await builder.OnEventAsync(new AgentTextDelta("token "), TestContext.Current.CancellationToken);
            }

            await builder.OnEventAsync(new TurnFinished(report), TestContext.Current.CancellationToken);
        }

        var snapshot = builder.Snapshot();

        // Growth is bounded structurally rather than sampled: the fold keeps at most the cap, so what is retained
        // is a cap's worth of items and not a session's worth of tokens. Two bytes a character plus a generous
        // fixed overhead per item; a transcript that kept the stream could not come in under 64 MB.
        var retained = snapshot.Sum(item => item switch
        {
            AssistantTextItem text => (text.Text.Length * 2) + 256,
            ThinkingItem thinking => (thinking.Text.Length * 2) + 256,
            UserMessageItem user => (user.Text.Length * 2) + 256,
            _ => 256,
        });

        Assert.Equal(TranscriptBuilder.DefaultMaxItems, snapshot.Count);
        Assert.True(retained < 64L * 1024 * 1024, $"{retained} bytes retained by {snapshot.Count} items");

        // The oldest blocks are the ones that went, which is what "trimmed while streaming" means.
        Assert.DoesNotContain(snapshot, item => item is ThinkingItem { Text: "thinking 0\n" });
    }

    private static TuiChatLoop Idle() =>
        new(new TuiObserver(new TranscriptBuilder()), new RespondingRunner());

    private static TuiShell Shell(TuiChatLoop loop) =>
        new(
            loop,
            ThemeCatalog.Resolve("dark"),
            TuiChatCommand.Status(".", Descriptor, AgentMode.Act, ApprovalMode.Ask));

    private static TuiObserver Observer() => new(new TranscriptBuilder());

    private static TerminalKey Ctrl(char value) =>
        TerminalKey.FromCharacter(new Rune(value), ConsoleModifiers.Control);

    private static ModelDescriptor Descriptor => new("demo", "demo-scripted", "Demo");

    /// <summary>A turn that ends as soon as it starts, which is all an idle shell needs.</summary>
    private sealed class RespondingRunner : IChatTurnRunner
    {
        public ValueTask<ChatTurnResult> RunAsync(
            string prompt,
            IAgentObserver observer,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(new ChatTurnResult(ChatTurnStatus.Completed));
    }

    /// <summary>A turn that streams for ever, the way a model answering a long prompt does.</summary>
    private sealed class BlockingRunner(TaskCompletionSource entered) : IChatTurnRunner
    {
        public async ValueTask<ChatTurnResult> RunAsync(
            string prompt,
            IAgentObserver observer,
            CancellationToken cancellationToken)
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            return new ChatTurnResult(ChatTurnStatus.Completed);
        }
    }

    /// <summary>A terminal that hands over to the scripted one and then fails, the way a vanished console does.</summary>
    private sealed class ThrowingTerminal : ITerminal
    {
        internal ScriptedTerminal Inner { get; } = new() { Width = 80, Height = 24 };

        public bool IsInteractive => true;

        public int Width => Inner.Width;

        public int Height => Inner.Height;

        public ColorDepth Depth => Inner.Depth;

        public bool SupportsUnicode => Inner.SupportsUnicode;

        public bool KeyAvailable => true;

        public TerminalKey ReadKey() => throw new InvalidOperationException("the console went away");

        public void Write(string text) => Inner.Write(text);

        public void Flush() => Inner.Flush();

        public void EnterAlternateScreen() => Inner.EnterAlternateScreen();

        public void LeaveAlternateScreen() => Inner.LeaveAlternateScreen();

        public void HideCursor() => Inner.HideCursor();

        public void ShowCursor() => Inner.ShowCursor();

        public void EnableBracketedPaste() => Inner.EnableBracketedPaste();

        public void DisableBracketedPaste() => Inner.DisableBracketedPaste();

        public void SetTitle(string title) => Inner.SetTitle(title);
    }
}

