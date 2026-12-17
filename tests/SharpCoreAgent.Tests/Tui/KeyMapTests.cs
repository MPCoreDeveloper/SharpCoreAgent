using System.Text;
using SharpCoreAgent.Cli.Tui;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The key map is the contract <c>plan.md</c> §5.4 publishes: a developer who learns Tab, Shift+Tab and
/// Ctrl+K in one session must find them in the next.
/// </summary>
public sealed class KeyMapTests
{
    [Theory]
    [InlineData(TerminalKeyKind.Enter, 0, 0, TuiCommand.Send)]
    [InlineData(TerminalKeyKind.Tab, 0, 0, TuiCommand.ToggleMode)]
    [InlineData(TerminalKeyKind.Tab, 0, 1, TuiCommand.ToggleAutoApprove)]
    [InlineData(TerminalKeyKind.Escape, 0, 0, TuiCommand.Dismiss)]
    [InlineData(TerminalKeyKind.PageUp, 0, 0, TuiCommand.PageUp)]
    [InlineData(TerminalKeyKind.Function, 0, 0, TuiCommand.Help)]
    public void TheDocumentedDefaultsResolve(TerminalKeyKind kind, int control, int shift, TuiCommand expected)
    {
        var modifiers = (control == 1 ? ConsoleModifiers.Control : 0)
            | (shift == 1 ? ConsoleModifiers.Shift : 0);
        var key = kind == TerminalKeyKind.Function
            ? new TerminalKey(TerminalKeyKind.Function, Modifiers: modifiers, Function: 1)
            : TerminalKey.Press(kind, modifiers);

        Assert.Equal(expected, KeyMap.Default.Resolve(key));
    }

    [Fact]
    public void ControlLettersResolveTheWayADeveloperNamesThem()
    {
        foreach (var (letter, command) in new (char Letter, TuiCommand Command)[]
        {
            ('K', TuiCommand.Palette),
            ('C', TuiCommand.Abort),
            ('D', TuiCommand.Exit),
            ('L', TuiCommand.Clear),
            ('R', TuiCommand.History),
            ('O', TuiCommand.Expand),
            ('Y', TuiCommand.Copy),
        })
        {
            var key = TerminalKey.FromCharacter(new Rune(letter), ConsoleModifiers.Control);
            Assert.Equal(command, KeyMap.Default.Resolve(key));
        }
    }

    [Fact]
    public void ShiftEnterAndFriendsAreNewlines()
    {
        Assert.Equal(
            TuiCommand.Newline,
            KeyMap.Default.Resolve(TerminalKey.Press(TerminalKeyKind.Enter, ConsoleModifiers.Shift)));
        Assert.Equal(
            TuiCommand.Newline,
            KeyMap.Default.Resolve(TerminalKey.Press(TerminalKeyKind.Enter, ConsoleModifiers.Control)));
        Assert.Equal(
            TuiCommand.Newline,
            KeyMap.Default.Resolve(TerminalKey.Press(TerminalKeyKind.Enter, ConsoleModifiers.Alt)));
    }

    [Fact]
    public void AnUnboundKeyResolvesToNothingRatherThanGuessing()
    {
        Assert.Null(KeyMap.Default.Resolve(TerminalKey.FromCharacter(new Rune('Q'), ConsoleModifiers.Control)));
        Assert.Null(KeyMap.Default.Resolve(TerminalKey.FromCharacter(new Rune('a'))));
    }

    [Fact]
    public void AnOverrideRebindsAndRemovesTheOldChord()
    {
        var map = KeyMap.Parse(
            [new KeyValuePair<string, string>("toggle-mode", "ctrl+t")],
            out var errors);

        Assert.Empty(errors);
        Assert.Null(map.Resolve(TerminalKey.Press(TerminalKeyKind.Tab)));
        Assert.Equal(
            TuiCommand.ToggleMode,
            map.Resolve(TerminalKey.FromCharacter(new Rune('T'), ConsoleModifiers.Control)));
    }

    [Fact]
    public void SeveralOverridesApplyInOrder()
    {
        var map = KeyMap.Parse(
            [
                new KeyValuePair<string, string>("palette", "Ctrl+P"),
                new KeyValuePair<string, string>("help", "Ctrl+H"),
            ],
            out var errors);

        Assert.Empty(errors);
        Assert.Equal(TuiCommand.Palette, map.Resolve(TerminalKey.FromCharacter(new Rune('P'), ConsoleModifiers.Control)));
        Assert.Equal(TuiCommand.Help, map.Resolve(TerminalKey.FromCharacter(new Rune('H'), ConsoleModifiers.Control)));
        Assert.Null(map.Resolve(TerminalKey.FromCharacter(new Rune('K'), ConsoleModifiers.Control)));
    }

    [Fact]
    public void AnUnknownActionIsReportedAndTheDefaultsSurvive()
    {
        var map = KeyMap.Parse(
            [new KeyValuePair<string, string>("launch-rocket", "Ctrl+R")],
            out var errors);

        var error = Assert.Single(errors);
        Assert.Contains("launch-rocket", error, StringComparison.Ordinal);
        Assert.Equal(TuiCommand.Palette, map.Resolve(TerminalKey.FromCharacter(new Rune('K'), ConsoleModifiers.Control)));
    }

    [Fact]
    public void AnUnknownChordIsReported()
    {
        _ = KeyMap.Parse(
            [new KeyValuePair<string, string>("palette", "Ctrl+Banana")],
            out var errors);

        var error = Assert.Single(errors);
        Assert.Contains("Ctrl+Banana", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ctrl+shift+k", "Ctrl+Shift+K")]
    [InlineData("Shift+Tab", "Shift+Tab")]
    [InlineData("f5", "F5")]
    [InlineData("PageUp", "PageUp")]
    [InlineData("enter", "Enter")]
    public void ChordsCanonicalise(string input, string expected)
    {
        Assert.True(KeyMap.TryParseChord(input, out var canonical));
        Assert.Equal(expected, canonical);
    }

    [Fact]
    public void AFunctionKeyCarriesItsNumberInTheChord()
    {
        var key = new TerminalKey(TerminalKeyKind.Function, Function: 5);

        Assert.Equal("F5", key.ToChord());
    }
}
