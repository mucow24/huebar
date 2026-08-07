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
        Assert.Equal(half.R, half.G);
        Assert.Equal(half.R, half.B);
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
