using System.Text;
using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Tools;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// Approval through the screen: the broker denies until a shell attaches, the dialog's own answer is the
/// outcome, and a cancellation is a denial on every path.
/// </summary>
public sealed class TuiApprovalTests
{
    [Fact]
    public async Task ABrokerWithNoSurfaceDenies()
    {
        var broker = new TuiApprovalBroker();

        Assert.False(broker.IsAttached);
        Assert.Equal(
            ApprovalOutcome.Denied,
            await broker.DecideAsync(Request(), CancellationToken.None));
    }

    [Fact]
    public async Task AnAttachedBrokerReturnsWhatTheDialogCollected()
    {
        var shell = Shell();
        var broker = new TuiApprovalBroker();
        broker.Attach(shell.AskApprovalAsync);

        var answer = broker.DecideAsync(Request(), CancellationToken.None).AsTask();
        var dialog = Assert.IsType<SharpCoreAgent.Cli.Tui.Dialogs.ApprovalDialog>(shell.Dialogs.Focused);

        await shell.HandleAsync(TerminalKey.FromCharacter(new Rune('t')), CancellationToken.None);

        Assert.Equal(ApprovalOutcome.ApprovedForTool, await answer);
        Assert.True(dialog.IsClosed);
    }

    [Fact]
    public async Task EscapeInTheDialogIsADenial()
    {
        var shell = Shell();
        var broker = new TuiApprovalBroker();
        broker.Attach(shell.AskApprovalAsync);

        var answer = broker.DecideAsync(Request(), CancellationToken.None).AsTask();
        await shell.HandleAsync(TerminalKey.Press(TerminalKeyKind.Escape), CancellationToken.None);

        Assert.Equal(ApprovalOutcome.Denied, await answer);
    }

    [Fact]
    public async Task CancellingTheQuestionDeniesItAndClosesTheDialog()
    {
        var shell = Shell();
        var broker = new TuiApprovalBroker();
        broker.Attach(shell.AskApprovalAsync);
        using var cancellation = new CancellationTokenSource();

        var answer = broker.DecideAsync(Request(), cancellation.Token).AsTask();
        Assert.True(shell.Dialogs.IsOpen);

        await cancellation.CancelAsync();

        Assert.Equal(ApprovalOutcome.Denied, await answer);
        Assert.False(shell.Dialogs.IsOpen);
    }

    [Fact]
    public async Task DetachingGoesBackToDenying()
    {
        var shell = Shell();
        var broker = new TuiApprovalBroker();
        broker.Attach(shell.AskApprovalAsync);
        broker.Detach();

        Assert.False(broker.IsAttached);
        Assert.Equal(ApprovalOutcome.Denied, await broker.DecideAsync(Request(), CancellationToken.None));
        Assert.False(shell.Dialogs.IsOpen);
    }

    [Fact]
    public async Task TheBrokerRefusesWhatItCannotAsk()
    {
        var broker = new TuiApprovalBroker();

        Assert.Throws<ArgumentNullException>(() => broker.Attach(null!));
        await Assert.ThrowsAsync<ArgumentNullException>(async () =>
            await broker.DecideAsync(null!, CancellationToken.None));
    }

    [Fact]
    public async Task ADelegateThatCancelsIsADenial()
    {
        var broker = new TuiApprovalBroker();
        broker.Attach((_, token) => throw new OperationCanceledException(token));

        Assert.Equal(
            ApprovalOutcome.Denied,
            await broker.DecideAsync(Request(), new CancellationToken(canceled: true)));
    }

    private static ToolApprovalRequest Request() => new(
        "write_file",
        ToolSafety.Destructive,
        "write src/a.cs",
        """{"path":"src/a.cs"}""");

    private static TuiShell Shell() => new(
        new TuiChatLoop(
            new TuiObserver(new TranscriptBuilder()),
            new ScriptedRunner()),
        ThemeCatalog.Resolve("dark"),
        new SessionStatus
        {
            Workspace = "C:\\work",
            ModelId = "deepseek:chat",
            Mode = AgentMode.Act,
            Approval = ApprovalMode.Ask,
        });
}
