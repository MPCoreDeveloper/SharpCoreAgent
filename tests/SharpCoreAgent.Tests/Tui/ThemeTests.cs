using SharpCoreAgent.Cli.Tui;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// A theme is only a look if it is readable. These tests compute the WCAG ratio of every pair the renderer
/// uses, so "the palette looks fine on my machine" is never the evidence.
/// </summary>
public sealed class ThemeTests
{
    public static TheoryData<string> ThemeIds()
    {
        var data = new TheoryData<string>();
        foreach (var definition in ThemeCatalog.Definitions)
        {
            data.Add(definition.Id);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ThemeIds))]
    public void EveryDefinitionResolvesToItself(string id)
    {
        var theme = ThemeCatalog.Resolve(id);

        Assert.Equal(id, theme.Id);
        Assert.False(string.IsNullOrWhiteSpace(theme.Label));
    }

    [Theory]
    [MemberData(nameof(ThemeIds))]
    public void BodyTextIsReadableOnItsOwnSurface(string id)
    {
        var theme = ThemeCatalog.Resolve(id);
        var ratio = theme.Text.Contrast(theme.Surface);

        Assert.True(ratio >= 4.5, $"{id}: text {theme.Text} on {theme.Surface} is {ratio:F2}:1");
    }

    [Theory]
    [MemberData(nameof(ThemeIds))]
    public void EveryAccentIsVisibleOnItsSurface(string id)
    {
        var theme = ThemeCatalog.Resolve(id);
        var accents = new (string Name, Rgb Color)[]
        {
            ("act", theme.Accents.Act),
            ("plan", theme.Accents.Plan),
            ("success", theme.Accents.Success),
            ("error", theme.Accents.Error),
            ("warning", theme.Accents.Warning),
            ("muted", theme.Accents.Muted),
        };

        foreach (var (name, color) in accents)
        {
            var ratio = color.Contrast(theme.Surface);
            Assert.True(ratio >= 3d, $"{id}: {name} {color} on {theme.Surface} is {ratio:F2}:1");
        }
    }

    [Theory]
    [MemberData(nameof(ThemeIds))]
    public void TheSelectionCarriesReadableText(string id)
    {
        var theme = ThemeCatalog.Resolve(id);
        var ratio = theme.TextOnSelection.Contrast(theme.Selection);

        Assert.True(ratio >= 4.5, $"{id}: selection text is {ratio:F2}:1");
    }

    [Fact]
    public void AutoKeepsTheTerminalBackgroundAndOnlyPicksTheVariant()
    {
        var dark = ThemeCatalog.Resolve(ThemeCatalog.AutoId, Rgb.FromHex("#101010"));
        var light = ThemeCatalog.Resolve(ThemeCatalog.AutoId, Rgb.FromHex("#fafafa"));

        Assert.Null(dark.Background);
        Assert.Equal(ThemeVariant.Dark, dark.Variant);
        Assert.Equal(Rgb.FromHex("#101010"), dark.Surface);

        Assert.Null(light.Background);
        Assert.Equal(ThemeVariant.Light, light.Variant);
    }

    [Fact]
    public void AnUnknownIdentifierFallsBackToAutoInsteadOfFailingASession()
    {
        Assert.Equal(ThemeCatalog.AutoId, ThemeCatalog.Resolve("no-such-theme").Id);
    }

    [Fact]
    public void ANamedThemeKeepsItsOwnAccent()
    {
        var tokyo = ThemeCatalog.Resolve("tokyo-night");

        Assert.Equal(Rgb.FromHex("#7aa2f7"), tokyo.Accents.Act);
        Assert.Equal(Rgb.FromHex("#1a1b26"), tokyo.Background);
    }

    [Fact]
    public void ADiffSurfaceIsDerivedFromTheThemeRatherThanBorrowed()
    {
        var theme = ThemeCatalog.Resolve("dark");

        Assert.NotEqual(theme.Surface, theme.Diff.AddedBackground);
        Assert.NotEqual(theme.Surface, theme.Diff.RemovedBackground);
        Assert.Equal(theme.Accents.Success, theme.Diff.AddedSign);
        Assert.Equal(theme.Accents.Error, theme.Diff.RemovedSign);
    }

    [Fact]
    public void ARaisedSurfaceSitsAboveTheBackgroundOnADarkTheme()
    {
        var theme = ThemeCatalog.Resolve("dark");

        Assert.True(theme.Raised.RelativeLuminance > theme.Surface.RelativeLuminance);
    }

    [Fact]
    public void BlackOnWhiteIsTheMaximumContrast()
    {
        Assert.Equal(21d, Rgb.Black.Contrast(Rgb.White), precision: 2);
    }

    [Theory]
    [InlineData("#79b8ff")]
    [InlineData("#14161b")]
    [InlineData("#ffffff")]
    public void AHexColourRoundTrips(string hex)
    {
        Assert.Equal(hex, Rgb.FromHex(hex).ToHex());
    }

    [Fact]
    public void AShortHexColourExpands()
    {
        Assert.Equal(new Rgb(0xAA, 0xBB, 0xCC), Rgb.FromHex("#abc"));
    }

    [Fact]
    public void OklabRoundTripsWithinOneStep()
    {
        var original = Rgb.FromHex("#268bd2");
        var again = Oklab.From(original).ToRgb();

        Assert.InRange(Math.Abs(again.R - original.R), 0, 1);
        Assert.InRange(Math.Abs(again.G - original.G), 0, 1);
        Assert.InRange(Math.Abs(again.B - original.B), 0, 1);
    }
}
