using Microsoft.Extensions.DependencyInjection;
using SharpCoreAgent.Application;
using SharpCoreAgent.Cli;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Domain;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Model;
using SharpCoreAgent.Infrastructure.Sessions;
using SharpCoreAgent.Tests.Support;
using SharpCoreAgent.Tests.Tools;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The full-screen session, run against a scripted screen. Before the terminal became a parameter this entry
/// point could only be exercised by a developer sitting in front of it, which is why it carried the last
/// uncovered block in <c>ChatCommand</c>.
/// </summary>
public sealed class TuiChatSessionTests
{
    [Fact]
    public async Task TheSessionRunsOnTheGivenTerminalAndExitsOnCtrlD()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var output = new StringWriter();
        using var error = new StringWriter();
        using var provider = new ServiceCollection().BuildServiceProvider();
        var terminal = new ScriptedTerminal { Width = 80, Height = 24 };
        terminal.Enqueue(TerminalKey.FromCharacter(new System.Text.Rune('d'), ConsoleModifiers.Control));

        var code = await TuiChatSession.RunAsync(
            CliOptions.Parse(["--no-session"], _ => null),
            scope,
            provider,
            new TuiApprovalBroker(),
            workspace.Root,
            new TuiSessionTarget(Session(workspace), new JsonFileSessionStore(), "sessions/one.json"),
            agent: null!,
            terminal,
            output,
            error);

        Assert.Equal(ExitCodes.Success, code);

        // Entered and left again: the assertion is on the sequence, because the flag is false once the session
        // has restored the terminal — which is the behaviour worth holding, not the state mid-run.
        Assert.Contains("\u001b[?1049h", terminal.Output, StringComparison.Ordinal);
        Assert.Contains("\u001b[?1049l", terminal.Output, StringComparison.Ordinal);
        Assert.False(terminal.AlternateScreen);
        Assert.Empty(output.ToString());
        Assert.Empty(error.ToString());
    }

    [Fact]
    public async Task FilesInThePanelReadsTheLastReportAndSaysThereIsNoneYet()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var output = new StringWriter();
        using var error = new StringWriter();
        using var provider = new ServiceCollection().BuildServiceProvider();
        var terminal = new ScriptedTerminal { Width = 80, Height = 24 };
        terminal.Enqueue(
            TerminalKey.FromCharacter(new System.Text.Rune('/')),
            TerminalKey.FromCharacter(new System.Text.Rune('f')),
            TerminalKey.FromCharacter(new System.Text.Rune('i')),
            TerminalKey.FromCharacter(new System.Text.Rune('l')),
            TerminalKey.FromCharacter(new System.Text.Rune('e')),
            TerminalKey.FromCharacter(new System.Text.Rune('s')),
            TerminalKey.Press(TerminalKeyKind.Enter),
            TerminalKey.FromCharacter(new System.Text.Rune('d'), ConsoleModifiers.Control));

        var code = await TuiChatSession.RunAsync(
            CliOptions.Parse(["--no-session"], _ => null),
            scope,
            provider,
            new TuiApprovalBroker(),
            workspace.Root,
            new TuiSessionTarget(Session(workspace), new JsonFileSessionStore(), "sessions/one.json"),
            agent: null!,
            terminal,
            output,
            error);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Contains("no turn has run yet", terminal.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheDumpSwitchPrintsTheFoldAsJsonLines()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var output = new StringWriter();
        using var error = new StringWriter();
        using var provider = new ServiceCollection().BuildServiceProvider();
        var terminal = new ScriptedTerminal { Width = 80, Height = 24 };
        terminal.Enqueue(TerminalKey.FromCharacter(new System.Text.Rune('d'), ConsoleModifiers.Control));

        var code = await TuiChatSession.RunAsync(
            CliOptions.Parse(["--no-session", "--dump-transcript"], _ => null),
            scope,
            provider,
            new TuiApprovalBroker(),
            workspace.Root,
            new TuiSessionTarget(Session(workspace), new JsonFileSessionStore(), "sessions/one.json"),
            agent: null!,
            terminal,
            output,
            error);

        Assert.Equal(ExitCodes.Success, code);

        // The session greets the developer with one notice, so the dump is that notice as a JSON line — the
        // smallest end-to-end proof that the switch reaches the fold rather than the screen.
        Assert.Contains("{\"type\":\"notice\"", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("\u001b", output.ToString(), StringComparison.Ordinal);
    }

    private static AgentSession Session(ToolTestWorkspace workspace) =>
        new(
            Workspace.Create(workspace.Root),
            new ModelDescriptor("deepseek", "deepseek-chat", "DeepSeek Chat"),
            ApprovalMode.Ask);
}
