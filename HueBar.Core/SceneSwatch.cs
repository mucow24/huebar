namespace HueBar.Core;

/// <summary>An sRGB colour, ready to put on screen. Bytes because that is what a bitmap wants and
/// what a test can assert exactly.</summary>
public readonly record struct SwatchColor(byte R, byte G, byte B);

/// <summary>
/// Turns a scene's palette into the handful of sRGB colours a swatch is drawn from.
///
/// <para>Lives in Core, and returns sRGB rather than chromaticities, because this is where the
/// arithmetic can be tested. The UI layer's job is to put these into a bitmap; if it had to do any
/// colour maths of its own, that maths would be untestable — the suite is headless and the WinUI
/// layer is deliberately outside it.</para>
///
/// <para>The conversion is the standard CIE path: <c>xy + Y → XYZ → linear sRGB → gamma</c>. Hue
/// documents a matrix of its own for the wider gamut its lamps can reach, but a swatch is shown on
/// a monitor, so sRGB's D65 matrix is the correct one — using Hue's would leave every colour
/// slightly off on screen in exchange for accuracy about light nobody is looking at.</para>
/// </summary>
public static class SceneSwatch
{
    /// <summary>
    /// The colours to draw for a scene.
    ///
    /// <para>The palette is preferred: it is the curated, deduplicated set the scene was designed
    /// around. Hue's own built-in scenes carry no palette at all, so those fall back to what the
    /// scene does to each lamp — which says the same thing, just one entry per light and with the
    /// repeats still in.</para>
    /// </summary>
    public static IReadOnlyList<SwatchColor> ForScene(HueSceneResource scene)
    {
        var fromPalette = ForPalette(scene.Palette);
        return fromPalette.Count > 0 ? fromPalette : ForActions(scene.Actions);
    }

    /// <summary>
    /// The distinct colours a scene sets its lights to, in order. Deduplicated because a built-in
    /// scene is typically the same white on every lamp — fourteen identical entries would draw
    /// fourteen identical bands, which is one band's worth of information and none of the room.
    /// </summary>
    public static IReadOnlyList<SwatchColor> ForActions(IEnumerable<HueSceneAction> actions)
    {
        var colors = new List<SwatchColor>();
        foreach (var entry in actions)
        {
            if (entry.Action is not { } state)
                continue;

            SwatchColor? color = state switch
            {
                { Color.Xy: { } xy } => FromXy(xy.X, xy.Y, Legible(BrightnessOf(state.Dimming))),
                { ColorTemperature: { } mirek } => FromMirek(mirek.Mirek, Legible(BrightnessOf(state.Dimming))),
                _ => null,
            };

            if (color is { } c && !colors.Contains(c))
                colors.Add(c);
        }
        return colors;
    }

    /// <summary>
    /// The colours to draw for a scene's palette, in palette order, or empty when there is none.
    /// Colours come first, then colour temperatures — a scene mixing both reads as its colours,
    /// with the whites as supporting tones.
    /// </summary>
    public static IReadOnlyList<SwatchColor> ForPalette(HueScenePalette? palette)
    {
        if (palette is null)
            return [];

        var colors = new List<SwatchColor>();

        foreach (var entry in palette.Color)
        {
            if (entry.Color?.Xy is not { } xy)
                continue;
            colors.Add(FromXy(xy.X, xy.Y, Legible(BrightnessOf(entry.Dimming))));
        }

        foreach (var entry in palette.ColorTemperature)
        {
            if (entry.ColorTemperature is not { } temperature)
                continue;
            colors.Add(FromMirek(temperature.Mirek, Legible(BrightnessOf(entry.Dimming))));
        }

        return colors;
    }

    /// <summary>
    /// At most <paramref name="max"/> colours, sampled evenly across <paramref name="colors"/>.
    ///
    /// <para>Used to keep a swatch legible: past a handful the bands get too thin to tell apart
    /// once scaled into the menu's icon slot. Sampling rather than truncating is the point — the
    /// first and last entries are always kept, so a six-colour palette shows its range rather than
    /// its opening.</para>
    /// </summary>
    public static IReadOnlyList<SwatchColor> Bands(IReadOnlyList<SwatchColor> colors, int max)
    {
        if (max <= 0 || colors.Count == 0)
            return [];
        if (colors.Count <= max)
            return colors;
        if (max == 1)
            return [colors[0]];

        // Spans the ends: i = max-1 maps to the last entry. Scaling by Count rather than Count-1
        // quietly takes the *first* `max` colours instead — for five colours into four bands it
        // picks 0,1,2,3 and drops the last, which is the opposite of the intent.
        var picked = new List<SwatchColor>(max);
        for (int i = 0; i < max; i++)
            picked.Add(colors[i * (colors.Count - 1) / (max - 1)]);
        return picked;
    }

    /// <summary>
    /// A chromaticity and a brightness as sRGB.
    /// </summary>
    /// <param name="x">CIE 1931 x.</param>
    /// <param name="y">CIE 1931 y. Zero is degenerate — a chromaticity with no luminance — and
    /// yields black rather than a division by zero.</param>
    /// <param name="brightness">0 to 1.</param>
    public static SwatchColor FromXy(double x, double y, double brightness)
    {
        if (y <= 0)
            return new SwatchColor(0, 0, 0);

        brightness = Math.Clamp(brightness, 0, 1);

        // The chromaticity is converted at full luminance, and brightness is applied only at the
        // end. Feeding brightness in as Y instead looks right and is not: the gamut normalisation
        // below divides by the peak channel, which cancels exactly the scaling that was just
        // applied. For any chromaticity saturated enough to overflow — which is everything except
        // near-neutral whites — that silently discards brightness altogether.
        const double capitalY = 1.0;
        double capitalX = (capitalY / y) * x;
        double capitalZ = (capitalY / y) * (1 - x - y);

        // XYZ → linear sRGB (D65).
        double r = (capitalX * 3.2404542) + (capitalY * -1.5371385) + (capitalZ * -0.4985314);
        double g = (capitalX * -0.9692660) + (capitalY * 1.8760108) + (capitalZ * 0.0415560);
        double b = (capitalX * 0.0556434) + (capitalY * -0.2040259) + (capitalZ * 1.0572252);

        // A lamp can be told to sit outside sRGB's triangle, which comes back as a negative
        // component. Lifting every channel by the shortfall desaturates towards white instead of
        // clipping to a hue that isn't the one asked for.
        double lowest = Math.Min(r, Math.Min(g, b));
        if (lowest < 0)
        {
            r -= lowest;
            g -= lowest;
            b -= lowest;
        }

        // Scale the set together so the brightest channel sits at 1 — the most intense version of
        // this hue a screen can show. Scaling together rather than clamping each channel is what
        // keeps the hue; clamping independently would shift it.
        double highest = Math.Max(r, Math.Max(g, b));
        if (highest <= 0)
            return new SwatchColor(0, 0, 0);

        r /= highest;
        g /= highest;
        b /= highest;

        // Now brightness, as the only thing scaling the result.
        return new SwatchColor(ToByte(r * brightness), ToByte(g * brightness), ToByte(b * brightness));
    }

    /// <summary>
    /// A colour temperature as sRGB, via the Planckian locus.
    /// </summary>
    /// <param name="mirek">Reciprocal megakelvin, as the bridge reports it.</param>
    /// <param name="brightness">0 to 1.</param>
    public static SwatchColor FromMirek(int mirek, double brightness)
    {
        if (mirek <= 0)
            return new SwatchColor(0, 0, 0);

        double kelvin = 1_000_000.0 / mirek;
        var (x, y) = PlanckianXy(kelvin);
        return FromXy(x, y, brightness);
    }

    /// <summary>
    /// The chromaticity of a black body at <paramref name="kelvin"/>, using the CIE's published
    /// cubic approximation of the Planckian locus. Accurate from 1667K to 25000K, which comfortably
    /// covers Hue's 2000K–6500K range.
    /// </summary>
    private static (double X, double Y) PlanckianXy(double kelvin)
    {
        kelvin = Math.Clamp(kelvin, 1667, 25000);
        double t = kelvin;
        double t2 = t * t;
        double t3 = t2 * t;

        double x = t <= 4000
            ? -0.2661239e9 / t3 - 0.2343589e6 / t2 + 0.8776956e3 / t + 0.179910
            : -3.0258469e9 / t3 + 2.1070379e6 / t2 + 0.2226347e3 / t + 0.240390;

        double x2 = x * x;
        double x3 = x2 * x;

        double y = t <= 2222 ? -1.1063814 * x3 - 1.34811020 * x2 + 2.18555832 * x - 0.20219683
            : t <= 4000 ? -0.9549476 * x3 - 1.37418593 * x2 + 2.09137015 * x - 0.16748867
            : 3.0817580 * x3 - 5.87338670 * x2 + 3.75112997 * x - 0.37001483;

        return (x, y);
    }

    /// <summary>
    /// Brightness as it should be *drawn*, which is not the same as the brightness the scene sets.
    ///
    /// <para>A swatch exists to be recognised at a glance — "the pink one" — so hue has to survive
    /// however dim the scene is. Hue's "Nightlight" is a real amber at brightness 0, and rendering
    /// that literally gives a black square that says nothing about the scene. Dimmer scenes still
    /// read as dimmer; they just never reach invisible.</para>
    ///
    /// <para>Deliberately not applied inside <see cref="FromXy"/>: that is a colour conversion and
    /// should stay honest, so zero brightness there really is black. This is a presentation choice
    /// and lives on the presentation path.</para>
    /// </summary>
    private static double Legible(double brightness) => 0.35 + (0.65 * Math.Clamp(brightness, 0, 1));

    /// <summary>Brightness as a 0–1 fraction. An entry with no dimming is shown at full
    /// brightness — the colour is the point, and dimming it to nothing would hide it.</summary>
    private static double BrightnessOf(HueDimming? dimming) =>
        dimming is null ? 1.0 : Math.Clamp(dimming.Brightness / 100.0, 0, 1);

    /// <summary>Linear light to an 8-bit sRGB channel, including the transfer curve. Skipping the
    /// curve is the classic way to get a swatch that is far too dark.</summary>
    private static byte ToByte(double linear)
    {
        linear = Math.Clamp(linear, 0, 1);
        double encoded = linear <= 0.0031308
            ? 12.92 * linear
            : 1.055 * Math.Pow(linear, 1.0 / 2.4) - 0.055;
        return (byte)Math.Round(Math.Clamp(encoded, 0, 1) * 255);
    }
}
