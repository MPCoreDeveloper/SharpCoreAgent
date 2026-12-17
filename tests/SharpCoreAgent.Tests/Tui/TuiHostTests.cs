using System.Text;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Tests.Support;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The host's whole job is to leave the terminal exactly as it found it, and to paint nothing that did not
/// change. Both are asserted against a scripted terminal, so no test needs a real console.
/// </summary>
public sealed class TuiHostTests
{
    private static readonly Rgb Pen = Rgb.FromHex("#e8eaed");

    [Fact]
    public void EnteringSetsTheModesAndLeavingRestoresThem()
    {
        var terminal = new ScriptedTerminal();
        using var host = new TuiHost(terminal);

        Assert.True(host.TryEnter());
        Assert.True(host.IsActive);
        Assert.True(terminal.AlternateScreen);
        Assert.True(terminal.BracketedPaste);
        Assert.Contains("\u001b[?1049h", terminal.Output, StringComparison.Ordinal);
        Assert.Contains("\u001b[?25l", terminal.Output, StringComparison.Ordinal);
        Assert.Contains("\u001b[?2004h", terminal.Output, StringComparison.Ordinal);

        host.Leave();

        Assert.False(host.IsActive);
        Assert.False(terminal.AlternateScreen);
        Assert.False(terminal.BracketedPaste);
        Assert.Contains("\u001b[?2004l", terminal.Output, StringComparison.Ordinal);
        Assert.Contains("\u001b[?25h", terminal.Output, StringComparison.Ordinal);
        Assert.Contains("\u001b[?1049l", terminal.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void APlainTerminalIsNeverEntered()
    {
        var terminal = new ScriptedTerminal { IsInteractive = false };
        using var host = new TuiHost(terminal);

        Assert.False(host.TryEnter());
        Assert.False(host.IsActive);
        Assert.Equal(string.Empty, terminal.Output);
    }

    [Fact]
    public void NoTuiWinsEvenOnAnInteractiveTerminal()
    {
        var terminal = new ScriptedTerminal();
        using var host = new TuiHost(terminal, forcePlain: true);

        Assert.False(host.TryEnter());
        Assert.Equal(string.Empty, terminal.Output);
    }

    [Fact]
    public void LeavingWhenNothingWasEnteredWritesNothing()
    {
        var terminal = new ScriptedTerminal();
        using var host = new TuiHost(terminal);

        host.Leave();

        Assert.Equal(string.Empty, terminal.Output);
        Assert.False(host.IsActive);
    }

    [Fact]
    public void PresentWritesOnlyTheCellsThatChanged()
    {
        var terminal = new ScriptedTerminal();
        using var host = new TuiHost(terminal);
        host.TryEnter();
        var screen = new Screen(8, 1, Pen);
        screen.Write(0, 0, "A", Pen);

        host.Present(screen);
        Assert.Contains("A", terminal.Output, StringComparison.Ordinal);

        var afterFirst = terminal.Output.Length;
        host.Present(screen);
        Assert.Equal(afterFirst, terminal.Output.Length);

        screen.Set(1, 0, new Rune('B'), Pen);
        host.Present(screen);
        Assert.True(terminal.Output.Length > afterFirst);
        Assert.Contains("B", terminal.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void DisposeRestoresTheTerminal()
    {
        var terminal = new ScriptedTerminal();
        var host = new TuiHost(terminal);
        host.TryEnter();

        host.Dispose();

        Assert.False(terminal.AlternateScreen);
        Assert.False(terminal.BracketedPaste);
        Assert.False(host.IsActive);
    }

    [Fact]
    public void KeysResolveThroughTheDefaultMap()
    {
        var terminal = new ScriptedTerminal();
        using var host = new TuiHost(terminal);
        terminal.Enqueue(
            TerminalKey.Press(TerminalKeyKind.Tab),
            TerminalKey.Press(TerminalKeyKind.Tab, ConsoleModifiers.Shift),
            TerminalKey.FromCharacter(new Rune('K'), ConsoleModifiers.Control),
            TerminalKey.FromCharacter(new Rune('C'), ConsoleModifiers.Control),
            TerminalKey.FromCharacter(new Rune('D'), ConsoleModifiers.Control));

        Assert.Equal(TuiCommand.ToggleMode, host.Resolve(host.ReadKey()));
        Assert.Equal(TuiCommand.ToggleAutoApprove, host.Resolve(host.ReadKey()));
        Assert.Equal(TuiCommand.Palette, host.Resolve(host.ReadKey()));
        Assert.Equal(TuiCommand.Abort, host.Resolve(host.ReadKey()));
        Assert.Equal(TuiCommand.Exit, host.Resolve(host.ReadKey()));
    }

    [Fact]
    public void AnOverrideRebindsTheCommandInsteadOfAddingASecondKey()
    {
        var map = KeyMap.Parse(
            [new KeyValuePair<string, string>("toggle-mode", "Ctrl+T")],
            out var errors);
        Assert.Empty(errors);

        var terminal = new ScriptedTerminal();
        using var host = new TuiHost(terminal, map);

        Assert.Null(host.Resolve(TerminalKey.Press(TerminalKeyKind.Tab)));
        Assert.Equal(
            TuiCommand.ToggleMode,
            host.Resolve(TerminalKey.FromCharacter(new Rune('T'), ConsoleModifiers.Control)));
    }
}
