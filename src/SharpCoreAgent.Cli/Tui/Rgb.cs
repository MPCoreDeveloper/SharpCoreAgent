using System.Globalization;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// One 24-bit colour, as the palette, the themes and the screen deal with it.
/// </summary>
/// <remarks>
/// Kept a struct because a frame touches thousands of them, and kept in sRGB because that is what a
/// terminal escape and a CSS custom property both carry. Contrast is computed here rather than in a
/// renderer, so a theme test and a live frame agree on what "readable" means.
/// </remarks>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    /// <summary>Gets pure black.</summary>
    public static Rgb Black { get; } = new(0, 0, 0);

    /// <summary>Gets pure white.</summary>
    public static Rgb White { get; } = new(255, 255, 255);

    /// <summary>
    /// Gets the WCAG relative luminance, between 0 and 1.
    /// </summary>
    public double RelativeLuminance
    {
        get
        {
            var r = Linear(R / 255d);
            var g = Linear(G / 255d);
            var b = Linear(B / 255d);
            return (0.2126 * r) + (0.7152 * g) + (0.0722 * b);
        }
    }

    /// <summary>
    /// Parses <c>#rgb</c> or <c>#rrggbb</c>.
    /// </summary>
    /// <param name="hex">The text, with or without the leading <c>#</c>.</param>
    /// <returns>The colour.</returns>
    /// <exception cref="FormatException">The text is not a six- or three-digit hexadecimal colour.</exception>
    public static Rgb FromHex(string hex) =>
        TryParse(hex, out var color)
            ? color
            : throw new FormatException($"'{hex}' is not a #rgb or #rrggbb colour.");

    /// <summary>
    /// Tries to parse <c>#rgb</c> or <c>#rrggbb</c>.
    /// </summary>
    /// <param name="hex">The text, with or without the leading <c>#</c>.</param>
    /// <param name="color">The colour when parsing succeeded.</param>
    /// <returns><see langword="true"/> when the text was a hexadecimal colour.</returns>
    public static bool TryParse(string? hex, out Rgb color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex))
        {
            return false;
        }

        var text = hex.AsSpan().TrimStart('#');
        if (text.Length == 3
            && byte.TryParse(text[..1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r3)
            && byte.TryParse(text[1..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g3)
            && byte.TryParse(text[2..3], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b3))
        {
            color = new Rgb((byte)(r3 * 17), (byte)(g3 * 17), (byte)(b3 * 17));
            return true;
        }

        if (text.Length == 6
            && byte.TryParse(text[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r)
            && byte.TryParse(text[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g)
            && byte.TryParse(text[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            color = new Rgb(r, g, b);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Formats the colour as <c>#rrggbb</c>, which is what the web UI's CSS custom properties take.
    /// </summary>
    /// <returns>The hexadecimal text.</returns>
    public string ToHex() => string.Create(CultureInfo.InvariantCulture, $"#{R:x2}{G:x2}{B:x2}");

    /// <summary>
    /// Computes the WCAG contrast ratio against another colour, between 1 and 21.
    /// </summary>
    /// <param name="other">The colour behind or in front of this one.</param>
    /// <returns>The ratio; 4.5 is the AA floor for body text.</returns>
    public double Contrast(Rgb other)
    {
        var first = RelativeLuminance;
        var second = other.RelativeLuminance;
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    /// <inheritdoc />
    public override string ToString() => ToHex();

    private static double Linear(double value) =>
        value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
}
