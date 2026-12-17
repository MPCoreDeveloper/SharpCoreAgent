namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// A palette as it is stored: an identifier, a name, an intent and optional overrides.
/// </summary>
/// <param name="Id">The identifier a setting holds.</param>
/// <param name="Label">The name a picker shows.</param>
/// <param name="Variant"><c>auto</c>, <c>dark</c> or <c>light</c>.</param>
/// <param name="Background">The background to paint, or null to keep the terminal's own.</param>
/// <param name="Foreground">The body colour, or null to derive it from the variant.</param>
/// <param name="Accents">The theme's own accents, or null to take the variant's.</param>
public sealed record ThemeDefinition(
    string Id,
    string Label,
    string Variant,
    string? Background,
    string? Foreground,
    ThemeAccents? Accents);

/// <summary>
/// Turns a definition and a detected terminal background into the palette a renderer paints with.
/// </summary>
public static partial class ThemeCatalog
{
    /// <summary>
    /// Resolves a theme identifier against the background the terminal reported.
    /// </summary>
    /// <param name="id">The identifier; unknown values fall back to <c>auto</c>.</param>
    /// <param name="detectedBackground">The terminal's reported background, or null when it did not answer.</param>
    /// <returns>The resolved palette.</returns>
    /// <remarks>
    /// <c>auto</c> keeps the terminal's background and only picks the dark or light variant from it, which is
    /// why <see cref="Theme.Background"/> stays null for that theme: painting a background the developer did
    /// not choose is how a "transparent" terminal theme stops being transparent.
    /// </remarks>
    public static Theme Resolve(string? id, Rgb? detectedBackground = null)
    {
        var definition = Find(id);
        var variant = definition.Variant switch
        {
            "dark" => ThemeVariant.Dark,
            "light" => ThemeVariant.Light,
            _ => detectedBackground is { } detected && detected.RelativeLuminance > 0.5
                ? ThemeVariant.Light
                : ThemeVariant.Dark,
        };

        var surface = definition.Background is { } painted
            ? Rgb.FromHex(painted)
            : detectedBackground ?? DefaultSurface(variant);
        var text = definition.Foreground is { } foreground
            ? Rgb.FromHex(foreground)
            : DefaultText(variant);
        var accents = definition.Accents ?? DefaultAccents(variant);
        var syntax = variant == ThemeVariant.Dark ? DarkSyntax : LightSyntax;
        var raised = variant == ThemeVariant.Dark ? Oklab.Lift(surface, 0.16) : Rgb.FromHex("#262626");
        var diff = ResolveDiff(definition, variant, surface, text, accents);

        return new Theme
        {
            Id = definition.Id,
            Label = definition.Label,
            Variant = variant,
            Background = definition.Background is null ? null : surface,
            Surface = surface,
            Raised = raised,
            Text = text,
            Accents = accents,
            Syntax = syntax,
            Diff = diff,
        };
    }

    /// <summary>Gets the body colour a variant uses when a theme names none.</summary>
    /// <param name="variant">The variant.</param>
    /// <returns>The colour.</returns>
    public static Rgb DefaultText(ThemeVariant variant) =>
        variant == ThemeVariant.Dark ? Rgb.FromHex("#e8eaed") : Rgb.FromHex("#1a1a1a");

    /// <summary>Gets the background a variant assumes when neither the theme nor the terminal names one.</summary>
    /// <param name="variant">The variant.</param>
    /// <returns>The colour.</returns>
    public static Rgb DefaultSurface(ThemeVariant variant) =>
        variant == ThemeVariant.Dark ? Rgb.FromHex("#14161b") : Rgb.FromHex("#ffffff");

    private static ThemeAccents DefaultAccents(ThemeVariant variant) =>
        variant == ThemeVariant.Dark ? DarkAccents : LightAccents;

    private static ThemeDiff ResolveDiff(
        ThemeDefinition definition,
        ThemeVariant variant,
        Rgb surface,
        Rgb text,
        ThemeAccents accents)
    {
        if (definition.Background is not null)
        {
            return DeriveDiff(surface, text, accents);
        }

        return variant == ThemeVariant.Dark ? DarkDiff : LightDiff;
    }

    private static ThemeDiff DeriveDiff(Rgb surface, Rgb text, ThemeAccents accents) => new(
        AddedBackground: Oklab.Mix(surface, accents.Success, 0.22),
        RemovedBackground: Oklab.Mix(surface, accents.Error, 0.22),
        AddedSign: accents.Success,
        RemovedSign: accents.Error,
        LineNumber: Oklab.Mix(text, surface, 0.4));
}
