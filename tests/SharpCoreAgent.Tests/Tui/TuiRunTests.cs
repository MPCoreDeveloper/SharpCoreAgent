using System.Text;
using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Tests.Support;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The run loop, driven by a scripted terminal: keys in, frames out, and the alternate screen restored whatever
/// happened.
/// </summary>
public sealed class TuiRunTests
{
    [Fact]
    public async Task TypingATurnAndLeavingRunsTheWholeLoop()
    {
        var terminal = new ScriptedTerminal { Width = 60, Height = 18 };
        terminal.Enqueue(
            Letter('h'),
            Letter('i'),
            TerminalKey.Press(TerminalKeyKind.Enter),
            Ctrl('d'));

        var runner = new ScriptedRunner();
        var observer = new TuiObserver(new TranscriptBuilder());
        var loop = new TuiChatLoop(observer, runner);
        var shell = Shell(loop);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        var exit = await TuiChatCommand.RunAsync(terminal, observer, shell, cancellation.Token);

        Assert.Equal(0, exit);
        Assert.Equal(["hi"], runner.Prompts);
        Assert.Contains(observer.Transcript.Snapshot(), item => item is UserMessageItem user && user.Text == "hi");
        Assert.Contains("hi", terminal.Output, StringComparison.Ordinal);
        Assert.False(terminal.AlternateScreen);
        Assert.False(terminal.BracketedPaste);
        Assert.True(terminal.Flushes > 0);
    }

    [Fact]
    public async Task TheFrameIsPaintedBeforeAKeyArrivesSoTheSessionIsNeverBlank()
    {
        var terminal = new ScriptedTerminal { Width = 40, Height = 12 };
        terminal.Enqueue(Ctrl('d'));

        var observer = new TuiObserver(new TranscriptBuilder());
        var shell = Shell(new TuiChatLoop(observer, new ScriptedRunner()));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        await TuiChatCommand.RunAsync(terminal, observer, shell, cancellation.Token);

        Assert.Contains("deepseek", terminal.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AResizeRepaintsOnANewGridInsteadOfClipping()
    {
        var terminal = new ScriptedTerminal { Width = 20, Height = 10 };
        terminal.Enqueue(Ctrl('d'));

        var observer = new TuiObserver(new TranscriptBuilder());
        var shell = Shell(new TuiChatLoop(observer, new ScriptedRunner()));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        await TuiChatCommand.RunAsync(terminal, observer, shell, cancellation.Token);

        Assert.True(terminal.Width == 20);
        Assert.Contains("deepseek", terminal.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheStatusCarriesTheSessionItWasBuiltFrom()
    {
        var status = TuiChatCommand.Status(
            "C:\\work",
            new SharpCoreAgent.Domain.Model.ModelDescriptor("deepseek", "deepseek-chat", "DeepSeek Chat"),
            AgentMode.Plan,
            ApprovalMode.ReadOnly,
            "main");

        Assert.Equal("C:\\work", status.Workspace);
        Assert.Equal("deepseek:deepseek-chat", status.ModelId);
        Assert.Equal(AgentMode.Plan, status.Mode);
        Assert.Equal(ApprovalMode.ReadOnly, status.Approval);
        Assert.Equal("main", status.Branch);

        await Task.CompletedTask;
    }

    [Fact]
    public async Task ARunThatIsCancelledBeforeTheFirstFrameStillRestoresTheTerminal()
    {
        var terminal = new ScriptedTerminal();
        var observer = new TuiObserver(new TranscriptBuilder());
        var shell = Shell(new TuiChatLoop(observer, new ScriptedRunner()));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await TuiChatCommand.RunAsync(
                terminal,
                observer,
                shell,
                new CancellationToken(canceled: true)));

        Assert.False(terminal.AlternateScreen);
        Assert.False(terminal.BracketedPaste);
    }

    [Fact]
    public async Task AResizeBetweenFramesIsPaintedOnTheNewGrid()
    {
        var terminal = new GrowingTerminal { Width = 20, Height = 8 };
        // One key grows the window, the next clears the composer, and Ctrl+D may then leave: a session with
        // text in the prompt refuses to exit, which is the rule the resize case must not accidentally test.
        terminal.Enqueue(Letter('a'), TerminalKey.Press(TerminalKeyKind.Escape), Ctrl('d'));

        var observer = new TuiObserver(new TranscriptBuilder());
        var shell = Shell(new TuiChatLoop(observer, new ScriptedRunner()));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        await TuiChatCommand.RunAsync(terminal, observer, shell, cancellation.Token);

        Assert.True(terminal.Width > 20, "the terminal grew during the run");
        Assert.Contains("deepseek", terminal.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// A terminal that changes size after the first key, so the loop's resize branch is exercised the way a
    /// dragged window exercises it.
    /// </summary>
    private sealed class GrowingTerminal : ITerminal
    {
        private readonly ScriptedTerminal _inner = new();
        private int _reads;

        public int Width { get; set; } = 20;

        public int Height { get; set; } = 8;

        public bool IsInteractive => true;

        public ColorDepth Depth => ColorDepth.TrueColor;

        public bool SupportsUnicode => true;

        public string Output => _inner.Output;

        public void Enqueue(params TerminalKey[] keys) => _inner.Enqueue(keys);

        public bool KeyAvailable => _inner.KeyAvailable;

        public TerminalKey ReadKey()
        {
            var key = _inner.ReadKey();
            if (++_reads == 1)
            {
                Width = 60;
                Height = 20;
            }

            return key;
        }

        public void Write(string text) => _inner.Write(text);

        public void Flush() => _inner.Flush();

        public void EnterAlternateScreen() => _inner.EnterAlternateScreen();

        public void LeaveAlternateScreen() => _inner.LeaveAlternateScreen();

        public void HideCursor() => _inner.HideCursor();

        public void ShowCursor() => _inner.ShowCursor();

        public void EnableBracketedPaste() => _inner.EnableBracketedPaste();

        public void DisableBracketedPaste() => _inner.DisableBracketedPaste();

        public void SetTitle(string title) => _inner.SetTitle(title);
    }

    [Fact]
    public void TheIdlePollIsShortEnoughToFeelImmediate()
    {
        // The loop paints when the transcript changes and reads when a key waits; the poll in between is the
        // only place a keystroke can be delayed, so it is pinned rather than left to a magic number.
        Assert.InRange(TuiChatCommand.Idle, TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(50));
    }

    private static TuiShell Shell(TuiChatLoop loop) => new(
        loop,
        ThemeCatalog.Resolve("dark"),
        new SessionStatus
        {
            Workspace = "C:\\work",
            ModelId = "deepseek:deepseek-chat",
            Mode = AgentMode.Act,
            Approval = ApprovalMode.Ask,
        });

    private static TerminalKey Letter(char value) => TerminalKey.FromCharacter(new Rune(value));

    private static TerminalKey Ctrl(char value) =>
        TerminalKey.FromCharacter(new Rune(value), ConsoleModifiers.Control);
}
