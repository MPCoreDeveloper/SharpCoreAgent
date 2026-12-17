using SharpCoreAgent.Cli.Tui;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// A palette is defined once in 24-bit and lowered by capability, so a 16-colour console shows the same
/// states in its own colours instead of escape sequences it does not understand.
/// </summary>
public sealed class ColorQuantizerTests
{
    [Theory]
    [InlineData("truecolor", "xterm-256color", ColorDepth.TrueColor)]
    [InlineData("24bit", "screen", ColorDepth.TrueColor)]
    [InlineData(null, "xterm-256color", ColorDepth.Ansi256)]
    [InlineData(null, "screen-256color", ColorDepth.Ansi256)]
    [InlineData(null, "xterm", ColorDepth.Ansi16)]
    [InlineData(null, null, ColorDepth.Ansi16)]
    public void TheEnvironmentDecidesTheDepth(string? colorTerm, string? term, ColorDepth expected)
    {
        Assert.Equal(expected, ColorQuantizer.Detect(colorTerm, term));
    }

    [Fact]
    public void TheCubeEndsAreThePaletteEnds()
    {
        Assert.Equal(16, ColorQuantizer.ToAnsi256(Rgb.Black));
        Assert.Equal(231, ColorQuantizer.ToAnsi256(Rgb.White));
    }

    [Fact]
    public void AGreyGoesToTheGreyRampRatherThanTheCube()
    {
        Assert.Equal(244, ColorQuantizer.ToAnsi256(Rgb.FromHex("#808080")));
    }

    [Theory]
    [InlineData("#000000", 0)]
    [InlineData("#ff0000", 9)]
    [InlineData("#00ff00", 10)]
    [InlineData("#ffffff", 15)]
    [InlineData("#c0c0c0", 7)]
    public void TheSixteenColourPaletteIsNearestFirst(string hex, int expected)
    {
        Assert.Equal(expected, ColorQuantizer.ToAnsi16(Rgb.FromHex(hex)));
    }

    [Fact]
    public void EveryDepthBuildsItsOwnSgrParameters()
    {
        var color = Rgb.FromHex("#79b8ff");

        Assert.Equal("38;2;121;184;255", ColorQuantizer.Foreground(color, ColorDepth.TrueColor));
        Assert.StartsWith("38;5;", ColorQuantizer.Foreground(color, ColorDepth.Ansi256), StringComparison.Ordinal);
        Assert.Equal("48;2;121;184;255", ColorQuantizer.Background(color, ColorDepth.TrueColor));
        Assert.StartsWith("48;5;", ColorQuantizer.Background(color, ColorDepth.Ansi256), StringComparison.Ordinal);
        Assert.DoesNotContain(";", ColorQuantizer.Foreground(color, ColorDepth.Ansi16), StringComparison.Ordinal);
    }

    [Fact]
    public void ASixteenColourScreenEmitsTheShortForm()
    {
        var screen = new Screen(1, 1, Rgb.Black, depth: ColorDepth.Ansi16);
        screen.Write(0, 0, "A", Rgb.Black);

        var frame = screen.Frame();

        Assert.Contains("\u001b[0;30m", frame, StringComparison.Ordinal);
        Assert.DoesNotContain("38;2", frame, StringComparison.Ordinal);
    }

    [Fact]
    public void ATwoHundredFiftySixColourScreenEmitsTheIndexedForm()
    {
        var screen = new Screen(1, 1, Rgb.White, depth: ColorDepth.Ansi256);
        screen.Write(0, 0, "A", Rgb.FromHex("#808080"));

        var frame = screen.Frame();

        Assert.Contains("38;5;244", frame, StringComparison.Ordinal);
    }
}
