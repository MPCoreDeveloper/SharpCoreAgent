using System.Text;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Cli.Tui.Dialogs;
using SharpCoreAgent.Domain.Model;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The palette and the pickers: filtering that stays stable, unavailable rows that are never offered, and a
/// preview that a dismissal always puts back.
/// </summary>
public sealed class DialogPaletteTests
{
    [Fact]
    public void ThePaletteNeverOffersACommandTheSessionCannotRun()
    {
        var palette = new CommandPaletteDialog(Entries());

        Assert.DoesNotContain(palette.Matches, entry => !entry.Enabled);
        Assert.DoesNotContain(palette.Matches, entry => entry.Command == "/secret");
        Assert.Equal(4, palette.Matches.Count);
    }

    [Theory]
    [InlineData("/compact", "cmp", true)]
    [InlineData("/theme", "THM", true)]
    [InlineData("/theme", "", true)]
    [InlineData("/theme", "zzz", false)]
    [InlineData("/model", "mdl", true)]
    public void TheFilterIsACaseInsensitiveSubsequence(string text, string query, bool expected) =>
        Assert.Equal(expected, CommandPaletteDialog.IsMatch(text, query));

    [Fact]
    public void TypingNarrowsTheListAndBackspaceWidensIt()
    {
        var palette = new CommandPaletteDialog(Entries());

        Type(palette, "cmp");
        Assert.Equal(["/compact"], palette.Matches.Select(entry => entry.Command));

        palette.OnKey(Key(TerminalKeyKind.Backspace));
        palette.OnKey(Key(TerminalKeyKind.Backspace));
        palette.OnKey(Key(TerminalKeyKind.Backspace));

        Assert.Equal(string.Empty, palette.Query);
        Assert.Equal(4, palette.Matches.Count);
    }

    [Fact]
    public void OrderStaysTheRegistryOrderSoTheSecondEnterRunsTheSameThing()
    {
        var palette = new CommandPaletteDialog(Entries());

        Type(palette, "o");

        Assert.Equal(["/help", "/compact", "/model"], palette.Matches.Select(entry => entry.Command));
    }

    [Fact]
    public void TheCursorWrapsAtBothEnds()
    {
        var palette = new CommandPaletteDialog(Entries());

        palette.OnKey(Key(TerminalKeyKind.Up));
        Assert.Equal(palette.Matches.Count - 1, palette.Index);

        palette.OnKey(Key(TerminalKeyKind.Down));
        Assert.Equal(0, palette.Index);
    }

    [Fact]
    public void EnterRunsTheHighlightedCommand()
    {
        var palette = new CommandPaletteDialog(Entries());
        palette.OnKey(Key(TerminalKeyKind.Down));

        palette.OnKey(Key(TerminalKeyKind.Enter));

        Assert.Equal("/theme", palette.Chosen);
        Assert.Equal(DialogResult.Accepted, palette.Result);
    }

    [Fact]
    public void EnterDoesNothingWhenNothingMatches()
    {
        var palette = new CommandPaletteDialog(Entries());
        Type(palette, "zzz");

        palette.OnKey(Key(TerminalKeyKind.Enter));

        Assert.Null(palette.Chosen);
        Assert.Equal(DialogResult.None, palette.Result);
        Assert.Contains(palette.Body(40), line => line.Text.Contains("no command", StringComparison.Ordinal));
    }

    [Fact]
    public void HomeEndAndPagingMoveThroughTheMatches()
    {
        var palette = new CommandPaletteDialog(Entries());
        Type(palette, "o");

        palette.OnKey(Key(TerminalKeyKind.End));
        Assert.Equal(palette.Matches.Count - 1, palette.Index);

        palette.OnKey(Key(TerminalKeyKind.PageUp));
        Assert.True(palette.OnKey(Key(TerminalKeyKind.PageUp)));

        palette.OnKey(Key(TerminalKeyKind.Home));
        Assert.Equal(0, palette.Index);

        Assert.True(palette.OnKey(Key(TerminalKeyKind.PageDown)));
    }

    [Fact]
    public void BackspaceOnAnEmptyQueryIsNotAnEdit()
    {
        var palette = new CommandPaletteDialog(Entries());

        Assert.False(palette.OnKey(Key(TerminalKeyKind.Backspace)));
        Assert.Equal(string.Empty, palette.Query);
    }

    [Fact]
    public void TheWindowFollowsTheCursorPastTheVisibleRows()
    {
        var entries = Enumerable.Range(0, 12).Select(i => new PaletteEntry($"/cmd{i}")).ToArray();
        var palette = new CommandPaletteDialog(entries);

        palette.OnKey(Key(TerminalKeyKind.End));
        var body = palette.Body(40);

        Assert.Contains(body, line => line.Text.Contains("/cmd11", StringComparison.Ordinal));
        Assert.Contains(body, line => line.Text.Contains("12 of 12", StringComparison.Ordinal));
        Assert.Equal(DialogResult.None, palette.Result);
        Assert.Null(palette.Chosen);
    }

    private static PaletteEntry[] Entries() =>
    [
        new("/help", "show the commands", "F1"),
        new("/theme", "pick a palette"),
        new("/compact", "compress the transcript"),
        new("/model", "switch model"),
        new("/secret", "not available here", Enabled: false),
    ];

    private static void Type(CommandPaletteDialog palette, string text)
    {
        foreach (var character in text)
        {
            palette.OnKey(TerminalKey.FromCharacter(new Rune(character)));
        }
    }

    private static TerminalKey Key(TerminalKeyKind kind) => TerminalKey.Press(kind);
}

/// <summary>
/// The pickers share one shape; these cases pin the parts a second picker would otherwise re-implement wrongly.
/// </summary>
public sealed class PickerTests
{
    [Fact]
    public void ADisabledRowIsSkippedAndSaysSo()
    {
        var picker = new ListPickerDialog(
            "Theme",
            [new PickerItem("a", "Auto"), new PickerItem("b", "Broken", Enabled: false), new PickerItem("c", "Cline")],
            selectedId: "a");

        picker.OnKey(Key(TerminalKeyKind.Down));

        Assert.Equal("c", picker.Selection?.Id);
        Assert.Contains(picker.Body(40), line => line.Text.Contains("(unavailable)", StringComparison.Ordinal));
    }

    [Fact]
    public void TheCursorPreviewsAndDismissalRestores()
    {
        var previews = new List<string>();
        var restored = 0;
        var picker = new ListPickerDialog(
            "Theme",
            [new PickerItem("a", "Auto"), new PickerItem("b", "Cline")],
            selectedId: "a",
            onHighlight: item => previews.Add(item.Id),
            onRestore: () => restored++);
        var host = new DialogHost();
        host.Open(picker);

        host.Handle(Key(TerminalKeyKind.Down));
        host.Handle(Key(TerminalKeyKind.Escape));

        Assert.Equal(["b"], previews);
        Assert.Equal(1, restored);
    }

    [Fact]
    public void EnterAcceptsTheSelection()
    {
        var picker = new ListPickerDialog("Model", [new PickerItem("a", "One"), new PickerItem("b", "Two")]);

        picker.OnKey(Key(TerminalKeyKind.Down));
        picker.OnKey(Key(TerminalKeyKind.Enter));

        Assert.Equal("b", picker.SelectedId);
        Assert.Equal(DialogResult.Accepted, picker.Result);
    }

    [Fact]
    public void TheThemePickerPutsThePaletteInForceBackWhenDismissed()
    {
        var themes = new[] { ThemeCatalog.Resolve("auto"), ThemeCatalog.Resolve("dark") };
        var shown = new List<string>();
        var picker = PickerDialogs.Theme(themes, "auto", theme => shown.Add(theme.Id));
        var host = new DialogHost();
        host.Open(picker);

        host.Handle(Key(TerminalKeyKind.Down));
        host.Handle(Key(TerminalKeyKind.Escape));

        Assert.Equal(["dark", "auto"], shown);
    }

    [Fact]
    public void TheModelPickerSpellsOutTheCapabilities()
    {
        var model = new ModelDescriptor(
            "deepseek",
            "deepseek-chat",
            "DeepSeek Chat",
            ContextWindow: 128_000,
            EmitsThinking: true);

        var picker = PickerDialogs.Model([model], model.QualifiedName);

        Assert.Equal("DeepSeek Chat", picker.Selection?.Label);
        Assert.Contains("128k ctx", picker.Selection?.Detail, StringComparison.Ordinal);
        Assert.Contains("thinking", picker.Selection?.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptyPickerSaysSoAndIgnoresNavigation()
    {
        var picker = new ListPickerDialog("Model", []);

        Assert.Contains(picker.Body(30), line => line.Text.Contains("nothing to choose", StringComparison.Ordinal));
        picker.OnKey(Key(TerminalKeyKind.Up));
        picker.OnKey(Key(TerminalKeyKind.Down));
        Assert.False(picker.OnKey(Key(TerminalKeyKind.Enter)));
        Assert.Null(picker.SelectedId);
        Assert.Null(picker.Selection);
    }

    [Fact]
    public void AnUnknownSelectedIdStartsAtTheFirstEnabledRow()
    {
        var picker = new ListPickerDialog(
            "Theme",
            [new PickerItem("a", "Auto", Enabled: false), new PickerItem("b", "Dark")],
            selectedId: "missing");

        Assert.Equal("b", picker.Selection?.Id);
    }

    [Fact]
    public void MovingPastTheEndStaysPut()
    {
        var picker = new ListPickerDialog("Model", [new PickerItem("a", "One"), new PickerItem("b", "Two")]);

        picker.OnKey(Key(TerminalKeyKind.Up));
        Assert.Equal("a", picker.Selection?.Id);

        // A page that would land past the end is ignored rather than jumping to the last row: paging is a
        // movement, and a movement that overshoots has nowhere to go.
        picker.OnKey(Key(TerminalKeyKind.PageDown));
        Assert.Equal("a", picker.Selection?.Id);

        picker.OnKey(Key(TerminalKeyKind.Down));
        picker.OnKey(Key(TerminalKeyKind.Down));
        Assert.Equal("b", picker.Selection?.Id);
    }

    [Fact]
    public void EnterOnTheOnlyUnavailableRowIsNotAChoice()
    {
        var picker = new ListPickerDialog("Model", [new PickerItem("a", "Broken", Enabled: false)], selectedId: "a");

        Assert.False(picker.OnKey(Key(TerminalKeyKind.Enter)));
        Assert.Null(picker.SelectedId);
        Assert.Equal(DialogResult.None, picker.Result);
    }

    [Fact]
    public void TheSessionPickerListsWhatTheStoreGaveIt()
    {
        var picker = PickerDialogs.Session(
            [new PickerItem("s1", "Today", "12 turns"), new PickerItem("s2", "Yesterday", "3 turns")],
            "s2");

        Assert.Equal("Yesterday", picker.Selection?.Label);
        Assert.Equal("Sessions", picker.Title);
    }

    [Fact]
    public void TheModelPickerOmitsWhatTheModelCannotDo()
    {
        var model = new ModelDescriptor("openai-compatible", "tiny", "Tiny", SupportsTools: false, SupportsImages: true);

        var picker = PickerDialogs.Model([model], currentQualified: null);

        Assert.Contains("no tools", picker.Selection?.Detail, StringComparison.Ordinal);
        Assert.Contains("images", picker.Selection?.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("ctx", picker.Selection?.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnknownThemeFallsBackToTheFirstPaletteAndRestoresIt()
    {
        var themes = new[] { ThemeCatalog.Resolve("auto"), ThemeCatalog.Resolve("dark") };
        var shown = new List<string>();
        var picker = PickerDialogs.Theme(themes, "no-such-theme", theme => shown.Add(theme.Id));
        var host = new DialogHost();
        host.Open(picker);

        host.Handle(Key(TerminalKeyKind.Escape));

        Assert.Equal("auto", picker.Selection?.Id);
        Assert.Equal(["auto"], shown);
    }

    [Fact]
    public void AnEmptyThemeCatalogIsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PickerDialogs.Theme([], "auto", _ => { }));
    }


    [Fact]
    public void PagingEndsHintsAndDetailsAreAllReachable()
    {
        var picker = new ListPickerDialog(
            "Model",
            [
                new PickerItem("a", "One", "first"),
                new PickerItem("b", "Two", "second"),
                new PickerItem("c", "Three", "third"),
            ],
            selectedId: "a");

        Assert.Equal(3, picker.Hints.Count);
        Assert.Contains(picker.Body(40), line => line.Text.Contains("first", StringComparison.Ordinal));

        picker.OnKey(Key(TerminalKeyKind.End));
        Assert.Equal("c", picker.Selection?.Id);
        Assert.Contains(picker.Body(40), line => line.Text.Contains("third", StringComparison.Ordinal));

        picker.OnKey(Key(TerminalKeyKind.Home));
        Assert.Equal("a", picker.Selection?.Id);

        picker.OnKey(Key(TerminalKeyKind.PageDown));
        picker.OnKey(Key(TerminalKeyKind.PageUp));
    }

    [Fact]
    public void HomeOnAnAllDisabledListStaysWhereItIs()
    {
        var picker = new ListPickerDialog("Model", [new PickerItem("a", "Broken", Enabled: false)]);

        Assert.True(picker.OnKey(Key(TerminalKeyKind.Home)));
        Assert.True(picker.OnKey(Key(TerminalKeyKind.End)));
        Assert.Equal("a", picker.Selection?.Id);
    }

    private static TerminalKey Key(TerminalKeyKind kind) => TerminalKey.Press(kind);
}
