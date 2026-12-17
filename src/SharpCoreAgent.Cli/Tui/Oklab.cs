namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// The perceptually uniform colour space Cline derives its surfaces in.
/// </summary>
/// <remarks>
/// A diff tint, a raised dialog and a lifted input field all need "one step lighter than the background".
/// In sRGB the same numeric step looks large on black and invisible on grey; in OKLAB the L channel is
/// uniform, so one step reads as one step on every theme. The conversion is a dozen lines of arithmetic
/// and saves every named palette from a hand-tuned exception.
/// </remarks>
public readonly record struct Oklab(double L, double A, double B)
{
    /// <summary>
    /// Converts an sRGB colour to OKLAB.
    /// </summary>
    /// <param name="color">The colour.</param>
    /// <returns>The same colour in OKLAB.</returns>
    public static Oklab From(Rgb color)
    {
        var r = LinearFromSrgb(color.R / 255d);
        var g = LinearFromSrgb(color.G / 255d);
        var b = LinearFromSrgb(color.B / 255d);

        var l = Math.Cbrt((0.4122214708 * r) + (0.5363325363 * g) + (0.0514459929 * b));
        var m = Math.Cbrt((0.2119034982 * r) + (0.6806995451 * g) + (0.1073969566 * b));
        var s = Math.Cbrt((0.0883024619 * r) + (0.2817188376 * g) + (0.6299787005 * b));

        return new Oklab(
            (0.2104542553 * l) + (0.7936177850 * m) - (0.0040720468 * s),
            (1.9779984951 * l) - (2.4285922050 * m) + (0.4505937099 * s),
            (0.0259040371 * l) + (0.7827717662 * m) - (0.8086757660 * s));
    }

    /// <summary>
    /// Converts OKLAB back to sRGB, clamping a component that falls outside the gamut.
    /// </summary>
    /// <returns>The nearest displayable colour.</returns>
    public Rgb ToRgb()
    {
        var l = Math.Pow(L + (0.3963377774 * A) + (0.2158037573 * B), 3);
        var m = Math.Pow(L - (0.1055613458 * A) - (0.0638541728 * B), 3);
        var s = Math.Pow(L - (0.0894841775 * A) - (1.2914855480 * B), 3);

        var r = (4.0767416621 * l) - (3.3077115913 * m) + (0.2309699292 * s);
        var g = (-1.2684380046 * l) + (2.6097574011 * m) - (0.3413193965 * s);
        var b = (-0.0041960863 * l) - (0.7034186147 * m) + (1.7076147010 * s);

        return new Rgb(ToSrgb(r), ToSrgb(g), ToSrgb(b));
    }

    /// <summary>
    /// Mixes two colours in OKLAB.
    /// </summary>
    /// <param name="from">The base colour.</param>
    /// <param name="to">The tint.</param>
    /// <param name="amount">How much of the tint to take, between 0 and 1.</param>
    /// <returns>The mixed colour.</returns>
    public static Rgb Mix(Rgb from, Rgb to, double amount)
    {
        var a = From(from);
        var b = From(to);
        return new Oklab(
            a.L + ((b.L - a.L) * amount),
            a.A + ((b.A - a.A) * amount),
            a.B + ((b.B - a.B) * amount)).ToRgb();
    }

    /// <summary>
    /// Lightens or darkens a colour by a fixed perceptual step.
    /// </summary>
    /// <param name="color">The base colour.</param>
    /// <param name="lift">The L delta; positive lifts, negative lowers.</param>
    /// <returns>The adjusted colour.</returns>
    public static Rgb Lift(Rgb color, double lift)
    {
        var oklab = From(color);
        return new Oklab(Math.Clamp(oklab.L + lift, 0d, 1d), oklab.A, oklab.B).ToRgb();
    }

    private static double LinearFromSrgb(double value) =>
        value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);

    private static byte ToSrgb(double value)
    {
        var clamped = Math.Clamp(value, 0d, 1d);
        var encoded = clamped <= 0.0031308 ? clamped * 12.92 : (1.055 * Math.Pow(clamped, 1 / 2.4)) - 0.055;
        return (byte)Math.Round(Math.Clamp(encoded, 0d, 1d) * 255);
    }
}
