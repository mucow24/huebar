using HueBar.Core;

namespace HueBar.Tests;

/// <summary>
/// The colour conversion behind scene swatches.
///
/// <para>The anchors here are the sRGB primaries and white point, which are *defined* as specific
/// CIE chromaticities by the sRGB standard. Feeding those in and getting pure red, green, blue and
/// white back verifies the conversion matrix against something external — unlike a test written
/// from the same arithmetic as the implementation, which would agree with a wrong matrix just as
/// happily.</para>
/// </summary>
public class SceneSwatchTests
{
    // The sRGB primaries and white point, from the standard.
    private const double RedX = 0.6400, RedY = 0.3300;
    private const double GreenX = 0.3000, GreenY = 0.6000;
    private const double BlueX = 0.1500, BlueY = 0.0600;
    private const double WhiteX = 0.3127, WhiteY = 0.3290;

    [Fact]
    public void The_srgb_red_primary_converts_to_pure_red()
    {
        var color = SceneSwatch.FromXy(RedX, RedY, brightness: 1.0);

        Assert.Equal(255, color.R);
        Assert.InRange(color.G, 0, 2);
        Assert.InRange(color.B, 0, 2);
    }

    [Fact]
    public void The_srgb_green_primary_converts_to_pure_green()
    {
        var color = SceneSwatch.FromXy(GreenX, GreenY, brightness: 1.0);

        Assert.Equal(255, color.G);
        Assert.InRange(color.R, 0, 2);
        Assert.InRange(color.B, 0, 2);
    }

    [Fact]
    public void The_srgb_blue_primary_converts_to_pure_blue()
    {
        var color = SceneSwatch.FromXy(BlueX, BlueY, brightness: 1.0);

        Assert.Equal(255, color.B);
        Assert.InRange(color.R, 0, 2);
        Assert.InRange(color.G, 0, 2);
    }

    [Fact]
    public void The_d65_white_point_converts_to_white()
    {
        var color = SceneSwatch.FromXy(WhiteX, WhiteY, brightness: 1.0);

        Assert.InRange(color.R, 253, 255);
        Assert.InRange(color.G, 253, 255);
        Assert.InRange(color.B, 253, 255);
    }

    [Fact]
    public void Brightness_is_gamma_encoded_rather_than_scaled_linearly()
    {
        // Half the *light* is not half the *number*. Skipping the sRGB transfer curve is the classic
        // way to end up with swatches that are far too dark, and it would put this near 128.
        var half = SceneSwatch.FromXy(WhiteX, WhiteY, brightness: 0.5);

        Assert.InRange(half.R, 180, 195);

        // Neutral to within a rounding unit rather than bit-exact: D65 does not land exactly on
        // (1,1,1) through the sRGB matrix, and normalising the chromaticity before applying
        // brightness carries that fraction into the result. A one-step difference between channels
        // is invisible; asserting exact equality would be pinning an artifact of the arithmetic.
        Assert.InRange(Math.Abs(half.R - half.G), 0, 1);
        Assert.InRange(Math.Abs(half.R - half.B), 0, 1);
    }

    [Fact]
    public void Zero_brightness_is_black()
    {
        Assert.Equal(new SwatchColor(0, 0, 0), SceneSwatch.FromXy(WhiteX, WhiteY, brightness: 0));
    }

    [Fact]
    public void A_chromaticity_with_no_luminance_is_black_rather_than_a_division_by_zero()
    {
        Assert.Equal(new SwatchColor(0, 0, 0), SceneSwatch.FromXy(0.3, 0.0, brightness: 1.0));
    }

    [Fact]
    public void A_colour_outside_the_srgb_gamut_still_yields_a_usable_colour()
    {
        // Hue lamps reach colours a monitor cannot show, which comes back from the matrix as a
        // negative channel. That has to desaturate towards white, not wrap around or clip to a
        // different hue.
        var color = SceneSwatch.FromXy(0.7, 0.28, brightness: 1.0);

        Assert.True(color.R > color.G && color.R > color.B, "a deep red should still read as red");
    }

    [Fact]
    public void Brightness_outside_zero_to_one_is_clamped()
    {
        Assert.Equal(
            SceneSwatch.FromXy(WhiteX, WhiteY, 1.0),
            SceneSwatch.FromXy(WhiteX, WhiteY, 5.0));
        Assert.Equal(new SwatchColor(0, 0, 0), SceneSwatch.FromXy(WhiteX, WhiteY, -1.0));
    }

    // ---- Brightness at saturated colours --------------------------------------
    //
    // Every other brightness test here uses the D65 white point, which is the one chromaticity
    // where the gamut normalisation in FromXy never fires — so a suite made only of those agrees
    // with a conversion that discards brightness entirely for coloured light. These ask the
    // question where it can actually go wrong.

    /// <summary>A saturated orange-red well outside sRGB's triangle, of the sort a Hue lamp
    /// genuinely produces.</summary>
    private const double DeepX = 0.675, DeepY = 0.322;

    [Fact]
    public void A_saturated_colour_gets_dimmer_as_brightness_falls()
    {
        var full = SceneSwatch.FromXy(DeepX, DeepY, 1.0);
        var most = SceneSwatch.FromXy(DeepX, DeepY, 0.75);
        var half = SceneSwatch.FromXy(DeepX, DeepY, 0.5);
        var quarter = SceneSwatch.FromXy(DeepX, DeepY, 0.25);

        static int Sum(SwatchColor c) => c.R + c.G + c.B;

        Assert.True(Sum(most) < Sum(full), $"0.75 should be dimmer than 1.0: {most} vs {full}");
        Assert.True(Sum(half) < Sum(most), $"0.5 should be dimmer than 0.75: {half} vs {most}");
        Assert.True(Sum(quarter) < Sum(half), $"0.25 should be dimmer than 0.5: {quarter} vs {half}");
    }

    [Fact]
    public void A_dimmed_colour_temperature_is_dimmer_than_a_bright_one()
    {
        // 447 mirek is ~2240K, warm enough that the normalisation fires — unlike the near-neutral
        // whites the other colour-temperature tests use.
        var dim = SceneSwatch.FromMirek(447, 0.3);
        var bright = SceneSwatch.FromMirek(447, 1.0);

        Assert.True(
            dim.R + dim.G + dim.B < bright.R + bright.G + bright.B,
            $"30% should be dimmer than 100%: {dim} vs {bright}");
    }

    [Fact]
    public void Dimming_a_saturated_colour_keeps_its_hue()
    {
        // Dimming must scale the colour, not desaturate it towards grey or shift it.
        var full = SceneSwatch.FromXy(DeepX, DeepY, 1.0);
        var dim = SceneSwatch.FromXy(DeepX, DeepY, 0.3);

        Assert.True(dim.R > dim.G && dim.R > dim.B, $"still red at 30%: {dim}");
        Assert.Equal(255, full.R);
    }

    // ---- Colour temperature ---------------------------------------------------

    [Fact]
    public void A_warm_white_reads_warm()
    {
        // 2700K, the classic incandescent point. Warm means more red than blue — if the Planckian
        // approximation were inverted this is what would catch it.
        var warm = SceneSwatch.FromMirek(mirek: 370, brightness: 1.0);

        Assert.True(warm.R > warm.G, $"expected R > G, got {warm}");
        Assert.True(warm.G > warm.B, $"expected G > B, got {warm}");
    }

    [Fact]
    public void A_cool_white_is_close_to_neutral()
    {
        // ~6500K, near D65. Not exactly neutral — the Planckian locus and D65 are close but not the
        // same point — so this asserts the channels are within a small spread rather than equal.
        var cool = SceneSwatch.FromMirek(mirek: 154, brightness: 1.0);

        int spread = Math.Max(cool.R, Math.Max(cool.G, cool.B))
                     - Math.Min(cool.R, Math.Min(cool.G, cool.B));
        Assert.True(spread < 40, $"expected a near-neutral white, got {cool} (spread {spread})");
    }

    [Fact]
    public void Warmer_is_redder_than_cooler()
    {
        // The ordering across the range, which no single point can establish.
        var warm = SceneSwatch.FromMirek(500, 1.0);  // 2000K
        var mid = SceneSwatch.FromMirek(370, 1.0);   // 2700K
        var cool = SceneSwatch.FromMirek(154, 1.0);  // 6500K

        Assert.True(warm.B < mid.B, "2000K should have less blue than 2700K");
        Assert.True(mid.B < cool.B, "2700K should have less blue than 6500K");
    }

    [Fact]
    public void A_nonsensical_mirek_is_black_rather_than_an_exception()
    {
        Assert.Equal(new SwatchColor(0, 0, 0), SceneSwatch.FromMirek(0, 1.0));
        Assert.Equal(new SwatchColor(0, 0, 0), SceneSwatch.FromMirek(-5, 1.0));
    }

    // ---- Choosing which colours to show ---------------------------------------

    private static SwatchColor[] Ramp(int count) =>
        Enumerable.Range(0, count).Select(i => new SwatchColor((byte)(i * 10), 0, 0)).ToArray();

    [Fact]
    public void A_palette_that_already_fits_is_left_alone()
    {
        var colors = Ramp(3);

        Assert.Equal(colors, SceneSwatch.Bands(colors, 4));
    }

    [Fact]
    public void Sampling_always_keeps_the_first_and_last_colour()
    {
        // The bug this exists to prevent: scaling by Count rather than Count-1 takes the first
        // `max` entries and silently drops the tail, which is the opposite of showing the range.
        var colors = Ramp(5);

        var bands = SceneSwatch.Bands(colors, 4);

        Assert.Equal(4, bands.Count);
        Assert.Equal(colors[0], bands[0]);
        Assert.Equal(colors[^1], bands[^1]);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(9)]
    [InlineData(20)]
    public void Sampling_spans_the_whole_palette_whatever_its_length(int paletteSize)
    {
        var colors = Ramp(paletteSize);

        var bands = SceneSwatch.Bands(colors, 4);

        Assert.Equal(4, bands.Count);
        Assert.Equal(colors[0], bands[0]);
        Assert.Equal(colors[^1], bands[^1]);
        Assert.Equal(bands, bands.Distinct());  // and no entry sampled twice
    }

    [Fact]
    public void Sampling_to_a_single_band_takes_the_first_colour()
    {
        Assert.Equal(new[] { Ramp(5)[0] }, SceneSwatch.Bands(Ramp(5), 1));
    }

    [Fact]
    public void Sampling_nothing_yields_nothing()
    {
        Assert.Empty(SceneSwatch.Bands([], 4));
        Assert.Empty(SceneSwatch.Bands(Ramp(3), 0));
    }

    // ---- Reading a palette ----------------------------------------------------

    private static HuePaletteColor Color(double x, double y, double? brightness = null) => new()
    {
        Color = new HueColor { Xy = new HueXy { X = x, Y = y } },
        Dimming = brightness is null ? null : new HueDimming { Brightness = brightness.Value },
    };

    [Fact]
    public void A_palette_becomes_one_swatch_colour_per_entry_in_order()
    {
        var palette = new HueScenePalette
        {
            Color = { Color(RedX, RedY), Color(GreenX, GreenY), Color(BlueX, BlueY) },
        };

        var colors = SceneSwatch.ForPalette(palette);

        Assert.Equal(3, colors.Count);
        Assert.Equal(255, colors[0].R);
        Assert.Equal(255, colors[1].G);
        Assert.Equal(255, colors[2].B);
    }

    [Fact]
    public void Colours_come_before_colour_temperatures()
    {
        // A scene mixing both should read as its colours, with the whites as supporting tones.
        var palette = new HueScenePalette
        {
            Color = { Color(RedX, RedY) },
            ColorTemperature =
            {
                new HuePaletteColorTemperature { ColorTemperature = new HueMirek { Mirek = 370 } },
            },
        };

        var colors = SceneSwatch.ForPalette(palette);

        Assert.Equal(2, colors.Count);
        Assert.Equal(255, colors[0].R);
        Assert.Equal(0, colors[0].B);          // the saturated colour
        Assert.True(colors[1].B > 0);          // the warm white, which is not fully saturated
    }

    [Fact]
    public void An_entry_with_no_dimming_is_shown_at_full_brightness()
    {
        // Not dimmed to nothing: the colour is the whole point of the swatch.
        var colors = SceneSwatch.ForPalette(new HueScenePalette { Color = { Color(WhiteX, WhiteY) } });

        Assert.InRange(Assert.Single(colors).R, 253, 255);
    }

    // ---- Legibility -----------------------------------------------------------
    //
    // A swatch exists to be recognised — "the pink one" — so hue has to survive however dim the
    // scene is. The floor lives on the palette path rather than in FromXy, which stays an honest
    // colour conversion where zero brightness really is black.

    [Fact]
    public void A_dimmed_entry_is_drawn_dimmer_but_still_clearly_visible()
    {
        var half = Assert.Single(SceneSwatch.ForPalette(
            new HueScenePalette { Color = { Color(WhiteX, WhiteY, brightness: 50) } }));
        var full = Assert.Single(SceneSwatch.ForPalette(
            new HueScenePalette { Color = { Color(WhiteX, WhiteY, brightness: 100) } }));

        Assert.True(half.R < full.R, "half brightness should read dimmer than full");
        Assert.True(half.R > 128, $"half brightness should still be plainly visible, got {half}");
    }

    [Fact]
    public void A_scene_at_zero_brightness_still_shows_its_colour()
    {
        // Hue's own "Nightlight" is a real amber at brightness 0. Drawn literally it is a black
        // square that says nothing about the scene, which is the opposite of the swatch's job.
        var colors = SceneSwatch.ForPalette(
            new HueScenePalette { Color = { Color(RedX, RedY, brightness: 0) } });

        var color = Assert.Single(colors);
        Assert.True(color.R > 100, $"expected a visible red, got {color}");
        Assert.True(color.R > color.G && color.R > color.B, $"expected it to still read red, got {color}");
    }

    [Fact]
    public void Brightness_ordering_survives_the_floor()
    {
        byte At(double brightness) => Assert.Single(SceneSwatch.ForPalette(
            new HueScenePalette { Color = { Color(WhiteX, WhiteY, brightness) } })).R;

        Assert.True(At(0) < At(50), "0% should read dimmer than 50%");
        Assert.True(At(50) < At(100), "50% should read dimmer than 100%");
    }

    // ---- Falling back to a scene's actions ------------------------------------

    private static HueSceneAction Act(double? mirek = null, double? brightness = null,
        double? x = null, double? y = null) => new()
    {
        Action = new HueLightState
        {
            ColorTemperature = mirek is null ? null : new HueMirek { Mirek = (int)mirek.Value },
            Color = x is null ? null : new HueColor { Xy = new HueXy { X = x.Value, Y = y!.Value } },
            Dimming = brightness is null ? null : new HueDimming { Brightness = brightness.Value },
        },
    };

    [Fact]
    public void A_scene_with_no_palette_falls_back_to_what_it_does_to_each_light()
    {
        // Hue's built-in scenes carry no palette at all, but every one of them says, per lamp, what
        // colour temperature it sets. Special-casing them by name would break on rename and miss
        // every other palette-less scene.
        var scene = new HueSceneResource
        {
            Id = "s1",
            Metadata = new HueMetadata { Name = "Concentrate" },
            Actions = { Act(mirek: 233, brightness: 100), Act(mirek: 233, brightness: 100) },
        };

        var swatch = SceneSwatch.ForScene(scene);

        var color = Assert.Single(swatch); // deduplicated: two lamps, one colour
        Assert.True(color.R + color.G + color.B > 0);
    }

    [Fact]
    public void Identical_lights_collapse_to_one_colour()
    {
        // A built-in scene is typically the same white on fourteen lamps. Fourteen identical bands
        // is one band's worth of information and none of the room.
        var scene = new HueSceneResource
        {
            Id = "s1",
            Metadata = new HueMetadata { Name = "Read" },
            Actions =
            {
                Act(mirek: 346, brightness: 100),
                Act(mirek: 346, brightness: 100),
                Act(mirek: 233, brightness: 100),
            },
        };

        Assert.Equal(2, SceneSwatch.ForScene(scene).Count);
    }

    [Fact]
    public void A_palette_wins_over_the_actions_when_both_are_present()
    {
        // The palette is the curated set; the actions are one entry per lamp with the repeats in.
        var scene = new HueSceneResource
        {
            Id = "s1",
            Metadata = new HueMetadata { Name = "Disturbia" },
            Palette = new HueScenePalette { Color = { Color(RedX, RedY) } },
            Actions = { Act(mirek: 233, brightness: 100), Act(mirek: 346, brightness: 100) },
        };

        Assert.Equal(255, Assert.Single(SceneSwatch.ForScene(scene)).R);
    }

    [Fact]
    public void A_scene_with_neither_a_palette_nor_usable_actions_has_nothing_to_draw()
    {
        var scene = new HueSceneResource
        {
            Id = "s1",
            Metadata = new HueMetadata { Name = "Empty" },
            Actions = { new HueSceneAction { Action = new HueLightState() } },
        };

        Assert.Empty(SceneSwatch.ForScene(scene));
    }

    [Fact]
    public void An_entry_with_no_chromaticity_is_skipped_rather_than_drawn_black()
    {
        var palette = new HueScenePalette
        {
            Color = { new HuePaletteColor { Color = null }, Color(RedX, RedY) },
        };

        var colors = SceneSwatch.ForPalette(palette);

        Assert.Equal(255, Assert.Single(colors).R);
    }

    [Fact]
    public void A_scene_with_no_palette_has_nothing_to_draw()
    {
        Assert.Empty(SceneSwatch.ForPalette(null));
        Assert.Empty(SceneSwatch.ForPalette(new HueScenePalette()));
    }
}
