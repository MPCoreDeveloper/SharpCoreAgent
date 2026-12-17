using System.Text;
using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Domain.Agents;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The shell routes keys; every case here is a keystroke and the state it is allowed to change.
/// </summary>
public sealed class TuiShellTests
{
    [Fact]
    public async Task TypingThenEnterSendsAndClearsTheComposer()
    {
        var runner = new ScriptedRunner();
        var shell = Shell(runner);

        await Type(shell, "hello");
        Assert.Equal("hello", shell.Composer.Text);

        var action = await shell.HandleAsync(Key(TerminalKeyKind.Enter), CancellationToken.None);

        Assert.Equal(ShellAction.Repaint, action);
        Assert.Equal(string.Empty, shell.Composer.Text);
        Assert.Equal(["hello"], runner.Prompts);
    }

    [Fact]
    public async Task ADialogSeesKeysBeforeTheComposer()
    {
        var shell = Shell(new ScriptedRunner());

        await shell.HandleAsync(Ctrl('k'), CancellationToken.None);
        Assert.True(shell.Dialogs.IsOpen);

        await Type(shell, "thm");

        var palette = Assert.IsType<SharpCoreAgent.Cli.Tui.Dialogs.CommandPaletteDialog>(shell.Dialogs.Focused);
        Assert.Equal("thm", palette.Query);
        Assert.Equal(string.Empty, shell.Composer.Text);

        await shell.HandleAsync(Key(TerminalKeyKind.Escape), CancellationToken.None);
        Assert.False(shell.Dialogs.IsOpen);
    }

    [Fact]
    public async Task EscapeClosesADialogBeforeItTouchesTheComposer()
    {
        var shell = Shell(new ScriptedRunner());
        await Type(shell, "draft");

        await shell.HandleAsync(new TerminalKey(TerminalKeyKind.Function, Function: 1), CancellationToken.None);
        Assert.True(shell.Dialogs.IsOpen);

        await shell.HandleAsync(Key(TerminalKeyKind.Escape), CancellationToken.None);

        Assert.False(shell.Dialogs.IsOpen);
        Assert.Equal("draft", shell.Composer.Text);

        await shell.HandleAsync(Key(TerminalKeyKind.Escape), CancellationToken.None);
        Assert.Equal(string.Empty, shell.Composer.Text);
    }

    [Fact]
    public async Task CtrlDRefusesWhenTheComposerHoldsText()
    {
        var shell = Shell(new ScriptedRunner());
        await Type(shell, "unsent");

        var action = await shell.HandleAsync(Ctrl('d'), CancellationToken.None);

        Assert.Equal(ShellAction.None, action);
        Assert.False(shell.Exited);
    }

    [Fact]
    public async Task CtrlDExitsFromAnEmptyComposer()
    {
        var shell = Shell(new ScriptedRunner());

        var action = await shell.HandleAsync(Ctrl('d'), CancellationToken.None);

        Assert.Equal(ShellAction.Exit, action);
        Assert.True(shell.Exited);
    }

    [Fact]
    public async Task TheFrameShowsWhatIsTyped()
    {
        var shell = Shell(new ScriptedRunner());
        await Type(shell, "hello world");
        var screen = new Screen(80, 24, shell.Theme.Text, shell.Theme.Background);

        shell.Render(screen);

        Assert.Contains("hello world", string.Join('\n', screen.SnapshotText()), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PageUpStopsFollowingAndTheBottomResumesIt()
    {
        var shell = Shell(new ScriptedRunner());

        await shell.HandleAsync(TerminalKey.Press(TerminalKeyKind.PageUp), CancellationToken.None);
        Assert.False(shell.FollowTail);
        Assert.True(shell.ScrollOffset > 0);

        await shell.HandleAsync(TerminalKey.Press(TerminalKeyKind.PageDown), CancellationToken.None);
        Assert.True(shell.FollowTail);
        Assert.Equal(0, shell.ScrollOffset);
    }

    [Fact]
    public async Task UpRecallsTheLastPrompt()
    {
        var shell = Shell(new ScriptedRunner());
        await Type(shell, "first prompt");
        await shell.HandleAsync(Key(TerminalKeyKind.Enter), CancellationToken.None);

        await Type(shell, "half typed");
        await shell.HandleAsync(Key(TerminalKeyKind.Up), CancellationToken.None);

        Assert.Equal("first prompt", shell.Composer.Text);
    }

    [Fact]
    public async Task CtrlCOnAnIdlePromptClearsWhatWasTyped()
    {
        var shell = Shell(new ScriptedRunner());
        await Type(shell, "never mind");

        await shell.HandleAsync(Ctrl('c'), CancellationToken.None);

        Assert.Equal(string.Empty, shell.Composer.Text);
    }

    [Fact]
    public async Task TabFlipsTheStatusBarWithTheMode()
    {
        var shell = Shell(new ScriptedRunner());

        await shell.HandleAsync(Key(TerminalKeyKind.Tab), CancellationToken.None);

        Assert.Equal(AgentMode.Plan, shell.Status.Mode);
    }

    [Fact]
    public async Task ThePaletteListsEveryCommandTheRegistryHas()
    {
        var shell = Shell(new ScriptedRunner());

        await shell.HandleAsync(Ctrl('k'), CancellationToken.None);

        var palette = Assert.IsType<SharpCoreAgent.Cli.Tui.Dialogs.CommandPaletteDialog>(shell.Dialogs.Focused);
        Assert.Equal(shell.Dialogs.IsOpen ? TuiCommandRegistry.Default.Commands.Count : 0, palette.Matches.Count);
    }

    [Fact]
    public async Task EveryEditingKeyReachesTheComposer()
    {
        var shell = Shell(new ScriptedRunner());
        await Type(shell, "abc");

        await shell.HandleAsync(Key(TerminalKeyKind.Home), CancellationToken.None);
        await shell.HandleAsync(Key(TerminalKeyKind.Right), CancellationToken.None);
        await shell.HandleAsync(Key(TerminalKeyKind.Delete), CancellationToken.None);
        Assert.Equal("ac", shell.Composer.Text);

        await shell.HandleAsync(Key(TerminalKeyKind.End), CancellationToken.None);
        await shell.HandleAsync(Key(TerminalKeyKind.Backspace), CancellationToken.None);
        Assert.Equal("a", shell.Composer.Text);

        await shell.HandleAsync(Key(TerminalKeyKind.Left), CancellationToken.None);
        await shell.HandleAsync(TerminalKey.Paste("xy"), CancellationToken.None);
        Assert.Equal("xya", shell.Composer.Text);
    }

    [Fact]
    public async Task EnterOnAnEmptyComposerSendsNothing()
    {
        var shell = Shell(new ScriptedRunner());

        Assert.Equal(ShellAction.None, await shell.HandleAsync(Key(TerminalKeyKind.Enter), CancellationToken.None));
    }

    [Fact]
    public async Task ShiftTabCyclesApprovalFromTheStatusBar()
    {
        var shell = Shell(new ScriptedRunner());

        await shell.HandleAsync(
            TerminalKey.Press(TerminalKeyKind.Tab, ConsoleModifiers.Shift),
            CancellationToken.None);

        Assert.Equal(ApprovalMode.AllowAll, shell.Status.Approval);
    }

    [Fact]
    public async Task CtrlCAbortsARunningTurn()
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
        var shell = Shell(runner);
        await Type(shell, "long");

        var turn = shell.HandleAsync(Key(TerminalKeyKind.Enter), CancellationToken.None);
        await entered.Task;

        await shell.HandleAsync(Ctrl('c'), CancellationToken.None);
        Assert.Equal(ShellAction.Repaint, await turn);
    }

    private static TuiShell Shell(ScriptedRunner runner) => new(
        new TuiChatLoop(new TuiObserver(new TranscriptBuilder()), runner),
        ThemeCatalog.Resolve("dark"),
        new SessionStatus
        {
            Workspace = "C:\\work",
            ModelId = "deepseek:chat",
            Mode = AgentMode.Act,
            Approval = ApprovalMode.Ask,
        });

    private static async Task Type(TuiShell shell, string text)
    {
        foreach (var character in text)
        {
            await shell.HandleAsync(
                TerminalKey.FromCharacter(new Rune(character)),
                CancellationToken.None);
        }
    }

    private static TerminalKey Key(TerminalKeyKind kind) => TerminalKey.Press(kind);

    private static TerminalKey Ctrl(char key) =>
        TerminalKey.FromCharacter(new Rune(key), ConsoleModifiers.Control);
}
