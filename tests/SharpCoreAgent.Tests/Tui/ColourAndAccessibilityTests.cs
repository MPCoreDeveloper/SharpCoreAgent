using SharpCoreAgent.Cli;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Model;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// T054: colour is the second signal, never the only one. These cases hold the two halves of that rule —
/// a colour-off path emits no escape byte at all, and a state keeps its glyph or its word in both glyph sets
/// and at every colour depth.
/// </summary>
public sealed class ColourAndAccessibilityTests
{
    private const string Escape = "\u001b";

    public static TheoryData<string> ColourOffWays() =>
    [
        "never",
        "NO_COLOR",
        "TERM=dumb",
        "redirected",
    ];

    [Theory]
    [MemberData(nameof(ColourOffWays))]
    public void EveryWayOfTurningColourOffProducesNoEscapeByte(string way)
    {
        var theme = way switch
        {
            "never" => AnsiTheme.Create(ColorChoice.Never, redirected: false),
            "NO_COLOR" => AnsiTheme.Create(ColorChoice.Auto, redirected: false, name => name == "NO_COLOR" ? "1" : null),
            "TERM=dumb" => AnsiTheme.Create(ColorChoice.Auto, redirected: false, name => name == "TERM" ? "dumb" : null),
            _ => AnsiTheme.Create(ColorChoice.Auto, redirected: true, _ => null),
        };

        Assert.False(theme.Enabled);
        Assert.DoesNotContain(Escape, theme.Dim("dim"), StringComparison.Ordinal);
        Assert.DoesNotContain(Escape, theme.Strong("strong"), StringComparison.Ordinal);
        Assert.DoesNotContain(Escape, theme.Accent("accent"), StringComparison.Ordinal);
        Assert.DoesNotContain(Escape, theme.Success("ok"), StringComparison.Ordinal);
        Assert.DoesNotContain(Escape, theme.Failure("no"), StringComparison.Ordinal);
        Assert.DoesNotContain(Escape, theme.Warning("warn"), StringComparison.Ordinal);
        Assert.DoesNotContain(Escape, theme.Path("a.cs"), StringComparison.Ordinal);
        Assert.DoesNotContain(Escape, theme.Diff("@@ -1 +1 @@\n-old\n+new"), StringComparison.Ordinal);
    }

    [Fact]
    public void AutoOnATerminalWithColourDoesEmitIt()
    {
        // The counterpart: without this the four cases above could pass on a theme that never paints.
        var theme = AnsiTheme.Create(ColorChoice.Auto, redirected: false, _ => null);

        Assert.True(theme.Enabled);
        Assert.Contains(Escape, theme.Dim("dim"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task JsonOutputNeverContainsAnEscapeByte()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var observer = new ConsoleObserver(output, error, json: true, quiet: false);

        await Drive(observer);

        Assert.DoesNotContain(Escape, output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Escape, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConsoleOutputWithColourOffNeverContainsAnEscapeByte()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var theme = AnsiTheme.Create(ColorChoice.Never, redirected: false);
        var observer = new ConsoleObserver(output, error, json: false, quiet: false, theme: theme);

        await Drive(observer);

        Assert.DoesNotContain(Escape, output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Escape, error.ToString(), StringComparison.Ordinal);
        Assert.NotEqual(string.Empty, output.ToString());
    }

    [Theory]
    [InlineData(ColorDepth.Ansi16)]
    [InlineData(ColorDepth.Ansi256)]
    public void AReducedDepthFrameNeverCarriesATrueColorSequence(ColorDepth depth)
    {
        var screen = new Screen(10, 2, Theme.Text, Theme.Background, depth);
        screen.Clear(Theme.Text, Theme.Background);
        screen.Write(0, 0, "ok", Theme.Accents.Success);

        var frame = screen.Frame();

        Assert.Contains(Escape, frame, StringComparison.Ordinal);
        Assert.DoesNotContain("38;2;", frame, StringComparison.Ordinal);
    }

    [Fact]
    public void ATrueColorFrameDoesCarryTheTwentyFourBitSequence()
    {
        var screen = new Screen(10, 2, Theme.Text, Theme.Background, ColorDepth.TrueColor);
        screen.Clear(Theme.Text, Theme.Background);
        screen.Write(0, 0, "ok", Theme.Accents.Success);

        Assert.Contains("38;2;", screen.Frame(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EveryGlyphIsAWordOrAMarkInBothSets(bool unicode)
    {
        var glyphs = Glyphs.For(unicode);

        Assert.NotEqual(string.Empty, glyphs.Prompt);
        Assert.NotEqual(string.Empty, glyphs.Tool);
        Assert.NotEqual(string.Empty, glyphs.ToolResult);
        Assert.NotEqual(string.Empty, glyphs.Summary);
        Assert.NotEqual(string.Empty, glyphs.Warning);
        Assert.NotEqual(string.Empty, glyphs.Error);
        Assert.NotEqual(string.Empty, glyphs.Gutter);
        Assert.NotEqual(string.Empty, glyphs.Bar);
        Assert.NotEqual(string.Empty, glyphs.OnRadio);
        Assert.NotEqual(string.Empty, glyphs.OffRadio);
        Assert.NotEqual(glyphs.OnRadio, glyphs.OffRadio);
    }

    [Fact]
    public void PlainSurfaceForcesTheUncolouredPalette()
    {
        var coloured = AnsiTheme.Create(ColorChoice.Always, redirected: false);

        Assert.True(coloured.Enabled);
        Assert.False(SurfaceSelection.PaletteFor(ChatSurface.Plain, coloured).Enabled);
        Assert.Same(coloured, SurfaceSelection.PaletteFor(ChatSurface.Console, coloured));
        Assert.Same(coloured, SurfaceSelection.PaletteFor(ChatSurface.Tui, coloured));
        Assert.Same(coloured, SurfaceSelection.PaletteFor(ChatSurface.Json, coloured));
    }

    [Fact]
    public void PlanAndActAreWordsInBothGlyphSetsSoNoColourIsNeededToTellThemApart()
    {
        Assert.Equal("Plan", Glyphs.Unicode.Plan);
        Assert.Equal("Act", Glyphs.Unicode.Act);
        Assert.Equal("Plan", Glyphs.Ascii.Plan);
        Assert.Equal("Act", Glyphs.Ascii.Act);
    }

    private static async Task Drive(ConsoleObserver observer)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await observer.OnEventAsync(new TurnStarted("demo:demo-scripted"), cancellationToken);
        await observer.OnEventAsync(new AgentThinkingDelta("weighing it up"), cancellationToken);
        await observer.OnEventAsync(new ToolRequested("c1", "read_file", """{"path":"a.txt"}"""), cancellationToken);
        await observer.OnEventAsync(new ToolFinished("c1", "read_file", false, "ok"), cancellationToken);
        await observer.OnEventAsync(new AgentTextDelta("answer"), cancellationToken);
        await observer.OnEventAsync(new TurnFinished(Report()), cancellationToken);
    }

    private static AgentReport Report() =>
        new()
        {
            Outcome = AgentOutcome.Completed,
            ModelId = "demo:demo-scripted",
            Usage = new TokenUsage(10, 5),
            Iterations = 1,
        };

    private static Theme Theme => ThemeCatalog.Resolve("dark");
}