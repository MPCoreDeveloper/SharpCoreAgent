namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// The eleven palettes Cline ships, as data, plus the resolution rules that turn one into a paintable
/// <see cref="Theme"/>.
/// </summary>
/// <remarks>
/// Ported from Cline's <c>apps/cli/src/tui/themes.ts</c> and <c>palette.ts</c> on 2026-12-16: the accent
/// semantics, the named accents and the dark/light base colours are the same values, because the point of
/// this round is that a developer recognises the session. Named themes carry their own accents and keep the
/// base syntax palette; per-theme syntax overrides are a Phase 5 concern, when the highlighter exists that
/// would use them.
/// </remarks>
public static partial class ThemeCatalog
{
    /// <summary>Gets the identifier of the theme that follows the terminal.</summary>
    public const string AutoId = "auto";

    private static readonly ThemeAccents DarkAccents = new(
        Act: Rgb.FromHex("#79b8ff"),
        Plan: Rgb.FromHex("#ffea7f"),
        Success: Rgb.FromHex("#99e89b"),
        Error: Rgb.FromHex("#ef4444"),
        Warning: Rgb.FromHex("#e5c07b"),
        Muted: Rgb.FromHex("#808080"));

    private static readonly ThemeAccents LightAccents = new(
        Act: Rgb.FromHex("#0f72cb"),
        Plan: Rgb.FromHex("#867100"),
        Success: Rgb.FromHex("#116329"),
        Error: Rgb.FromHex("#b42318"),
        Warning: Rgb.FromHex("#8a6d00"),
        Muted: Rgb.FromHex("#6e7781"));

    private static readonly ThemeSyntax DarkSyntax = new(
        Keyword: Rgb.FromHex("#d7a0e3"),
        Type: Rgb.FromHex("#dfca7d"),
        StringLiteral: Rgb.FromHex("#99e89b"),
        Number: Rgb.FromHex("#f0ad7f"),
        Comment: Rgb.FromHex("#5c6370"),
        Function: Rgb.FromHex("#79b8ff"),
        Property: Rgb.FromHex("#ee939b"),
        Punctuation: Rgb.FromHex("#abb2bf"));

    private static readonly ThemeSyntax LightSyntax = new(
        Keyword: Rgb.FromHex("#cf222e"),
        Type: Rgb.FromHex("#953800"),
        StringLiteral: Rgb.FromHex("#0a3069"),
        Number: Rgb.FromHex("#0550ae"),
        Comment: Rgb.FromHex("#6e7781"),
        Function: Rgb.FromHex("#8250df"),
        Property: Rgb.FromHex("#0550ae"),
        Punctuation: Rgb.FromHex("#57606a"));

    private static readonly ThemeDiff DarkDiff = new(
        AddedBackground: Rgb.FromHex("#1a4d1a"),
        RemovedBackground: Rgb.FromHex("#4d1a1a"),
        AddedSign: Rgb.FromHex("#99e89b"),
        RemovedSign: Rgb.FromHex("#ef4444"),
        LineNumber: Rgb.FromHex("#888888"));

    private static readonly ThemeDiff LightDiff = new(
        AddedBackground: Rgb.FromHex("#e6ffed"),
        RemovedBackground: Rgb.FromHex("#ffebe9"),
        AddedSign: Rgb.FromHex("#116329"),
        RemovedSign: Rgb.FromHex("#b42318"),
        LineNumber: Rgb.FromHex("#57606a"));

    /// <summary>Gets the palettes in display order, the way a picker lists them.</summary>
    public static IReadOnlyList<ThemeDefinition> Definitions { get; } =
    [
        new(AutoId, "Auto", "auto", null, null, null),
        new("dark", "Cline Dark", "dark", "#14161b", "#e8eaed", null),
        new("light", "Cline Light", "light", "#ffffff", "#1a1a1a", null),
        new("tokyo-night", "Tokyo Night", "dark", "#1a1b26", "#c0caf5", Named("#7aa2f7", "#e0af68", "#9ece6a", "#f7768e")),
        new("gruvbox-dark", "Gruvbox Dark", "dark", "#282828", "#ebdbb2", Named("#83a598", "#fabd2f", "#b8bb26", "#fb4934")),
        new("nord", "Nord", "dark", "#2e3440", "#d8dee9", Named("#88c0d0", "#ebcb8b", "#a3be8c", "#bf616a")),
        new("dracula", "Dracula", "dark", "#282a36", "#f8f8f2", Named("#bd93f9", "#f1fa8c", "#50fa7b", "#ff5555")),
        new("catppuccin-mocha", "Catppuccin Mocha", "dark", "#1e1e2e", "#cdd6f4", Named("#89b4fa", "#f9e2af", "#a6e3a1", "#f38ba8")),
        new("one-dark", "One Dark", "dark", "#282c34", "#abb2bf", Named("#61afef", "#e5c07b", "#98c379", "#e06c75")),
        new("solarized-dark", "Solarized Dark", "dark", "#002b36", "#93a1a1", Named("#268bd2", "#b58900", "#859900", "#dc322f")),
        // Solarized Light's canonical body colour (#657b83) measures 4.13:1 on its parchment background;
        // base01 (#586e75) is the same family one step darker and clears the AA floor the theme test holds.
        new("solarized-light", "Solarized Light", "light", "#fdf6e3", "#586e75", Named("#268bd2", "#8a6d00", "#7a8c00", "#dc322f", ThemeVariant.Light)),
    ];

    /// <summary>
    /// Finds a definition by identifier, falling back to <c>auto</c> rather than failing a session.
    /// </summary>
    /// <param name="id">The identifier, case-insensitive.</param>
    /// <returns>The definition; <c>auto</c> when the identifier is unknown.</returns>
    public static ThemeDefinition Find(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return Definitions[0];
        }

        var wanted = id.Trim();
        return Definitions.FirstOrDefault(definition =>
            string.Equals(definition.Id, wanted, StringComparison.OrdinalIgnoreCase)) ?? Definitions[0];
    }

    private static ThemeAccents Named(
        string act,
        string plan,
        string success,
        string error,
        ThemeVariant variant = ThemeVariant.Dark)
    {
        var defaults = variant == ThemeVariant.Dark ? DarkAccents : LightAccents;
        return new ThemeAccents(
            Act: Rgb.FromHex(act),
            Plan: Rgb.FromHex(plan),
            Success: Rgb.FromHex(success),
            Error: Rgb.FromHex(error),
            Warning: defaults.Warning,
            Muted: defaults.Muted);
    }
}
