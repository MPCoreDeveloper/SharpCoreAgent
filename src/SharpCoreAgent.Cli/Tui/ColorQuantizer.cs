using System.Globalization;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// How many colours the terminal can take.
/// </summary>
public enum ColorDepth
{
    /// <summary>The sixteen ANSI colours; the floor every terminal supports.</summary>
    Ansi16,

    /// <summary>The xterm 256-colour cube and grey ramp.</summary>
    Ansi256,

    /// <summary>24-bit colour, the default on every modern terminal.</summary>
    TrueColor,
}

/// <summary>
/// Detects a terminal's colour capability and maps a palette colour onto it.
/// </summary>
/// <remarks>
/// The renderer always works in 24-bit <see cref="Rgb"/>; this type is the only place that lowers a colour to
/// what the terminal can display, so a theme is defined once and still readable on a 16-colour console.
/// Capability is separate from policy: whether colour is allowed at all is the plain/`NO_COLOR` decision.
/// </remarks>
public static class ColorQuantizer
{
    private static readonly Rgb[] Ansi16Palette =
    [
        Rgb.FromHex("#000000"),
        Rgb.FromHex("#800000"),
        Rgb.FromHex("#008000"),
        Rgb.FromHex("#808000"),
        Rgb.FromHex("#000080"),
        Rgb.FromHex("#800080"),
        Rgb.FromHex("#008080"),
        Rgb.FromHex("#c0c0c0"),
        Rgb.FromHex("#808080"),
        Rgb.FromHex("#ff0000"),
        Rgb.FromHex("#00ff00"),
        Rgb.FromHex("#ffff00"),
        Rgb.FromHex("#0000ff"),
        Rgb.FromHex("#ff00ff"),
        Rgb.FromHex("#00ffff"),
        Rgb.FromHex("#ffffff"),
    ];

    private static readonly int[] CubeLevels = [0, 95, 135, 175, 215, 255];

    /// <summary>
    /// Detects the capability from the environment a terminal reports itself in.
    /// </summary>
    /// <param name="colorTerm">The <c>COLORTERM</c> value.</param>
    /// <param name="term">The <c>TERM</c> value.</param>
    /// <returns>The depth the terminal can take.</returns>
    public static ColorDepth Detect(string? colorTerm, string? term)
    {
        if (!string.IsNullOrWhiteSpace(colorTerm)
            && (colorTerm.Contains("truecolor", StringComparison.OrdinalIgnoreCase)
                || colorTerm.Contains("24bit", StringComparison.OrdinalIgnoreCase)))
        {
            return ColorDepth.TrueColor;
        }

        return !string.IsNullOrWhiteSpace(term) && term.Contains("256", StringComparison.Ordinal)
            ? ColorDepth.Ansi256
            : ColorDepth.Ansi16;
    }

    /// <summary>
    /// Builds the SGR parameters that set a foreground colour at a depth.
    /// </summary>
    /// <param name="color">The colour.</param>
    /// <param name="depth">The terminal's depth.</param>
    /// <returns>The parameters, without the leading escape or the trailing <c>m</c>.</returns>
    public static string Foreground(Rgb color, ColorDepth depth) => depth switch
    {
        ColorDepth.TrueColor => string.Create(
            CultureInfo.InvariantCulture,
            $"38;2;{color.R};{color.G};{color.B}"),
        ColorDepth.Ansi256 => string.Create(CultureInfo.InvariantCulture, $"38;5;{ToAnsi256(color)}"),
        _ => Ansi16Code(ToAnsi16(color), foreground: true),
    };

    /// <summary>
    /// Builds the SGR parameters that set a background colour at a depth.
    /// </summary>
    /// <param name="color">The colour.</param>
    /// <param name="depth">The terminal's depth.</param>
    /// <returns>The parameters, without the leading escape or the trailing <c>m</c>.</returns>
    public static string Background(Rgb color, ColorDepth depth) => depth switch
    {
        ColorDepth.TrueColor => string.Create(
            CultureInfo.InvariantCulture,
            $"48;2;{color.R};{color.G};{color.B}"),
        ColorDepth.Ansi256 => string.Create(CultureInfo.InvariantCulture, $"48;5;{ToAnsi256(color)}"),
        _ => Ansi16Code(ToAnsi16(color), foreground: false),
    };

    /// <summary>
    /// Finds the closest of the sixteen ANSI colours.
    /// </summary>
    /// <param name="color">The colour.</param>
    /// <returns>The palette index, 0–15.</returns>
    public static int ToAnsi16(Rgb color)
    {
        var best = 0;
        var bestDistance = int.MaxValue;
        for (var index = 0; index < Ansi16Palette.Length; index++)
        {
            var distance = Distance(color, Ansi16Palette[index]);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = index;
            }
        }

        return best;
    }

    private static string Ansi16Code(int index, bool foreground)
    {
        int code;
        if (index < 8)
        {
            code = foreground ? 30 + index : 40 + index;
        }
        else
        {
            code = foreground ? 90 + index - 8 : 100 + index - 8;
        }

        return code.ToString(CultureInfo.InvariantCulture);
    }

    private static int Distance(Rgb left, Rgb right)
    {
        var r = left.R - right.R;
        var g = left.G - right.G;
        var b = left.B - right.B;
        return (r * r) + (g * g) + (b * b);
    }

    /// <summary>
    /// Finds the closest xterm-256 index, choosing between the 6×6×6 cube and the grey ramp.
    /// </summary>
    /// <param name="color">The colour.</param>
    /// <returns>The palette index, 16–255.</returns>
    public static int ToAnsi256(Rgb color)
    {
        var red = NearestCubeIndex(color.R);
        var green = NearestCubeIndex(color.G);
        var blue = NearestCubeIndex(color.B);
        var cubeColor = new Rgb(
            (byte)CubeLevels[red],
            (byte)CubeLevels[green],
            (byte)CubeLevels[blue]);
        var cubeIndex = 16 + (red * 36) + (green * 6) + blue;

        var average = (color.R + color.G + color.B) / 3;
        var greyLevel = Math.Clamp((int)Math.Round((average - 8) / 10d, MidpointRounding.AwayFromZero), 0, 23);
        var greyValue = (byte)(8 + (greyLevel * 10));

        return Distance(color, cubeColor) <= Distance(color, new Rgb(greyValue, greyValue, greyValue))
            ? cubeIndex
            : 232 + greyLevel;
    }

    private static int NearestCubeIndex(byte value)
    {
        var best = 0;
        var bestDistance = int.MaxValue;
        for (var index = 0; index < CubeLevels.Length; index++)
        {
            var distance = Math.Abs(CubeLevels[index] - value);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = index;
            }
        }

        return best;
    }
}

