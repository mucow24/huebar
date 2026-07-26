using System.Reflection;
using System.Text.RegularExpressions;
using HueBar.Core;

namespace HueBar.Tests;

public class SystemThemeTests
{
    // The contract of the Windows AppsUseLightTheme DWORD: only an explicit 0 means dark; a 1,
    // a missing value (null), or anything of an unexpected type is treated as light — exactly how
    // Windows itself falls back. Registry.GetValue hands us the value boxed as object, so the
    // mapping has to cope with the wrong-type cases too.
    [Theory]
    [InlineData(0, AppTheme.Dark)]
    [InlineData(1, AppTheme.Light)]
    [InlineData(null, AppTheme.Light)]     // key absent
    [InlineData(2, AppTheme.Light)]        // unexpected number
    [InlineData("0", AppTheme.Light)]      // unexpected type: a string, not a DWORD
    public void FromRegistryValue_maps_the_apps_use_light_theme_dword(object? raw, AppTheme expected)
    {
        Assert.Equal(expected, SystemTheme.FromRegistryValue(raw));
    }
}

public class ThemePaletteTests
{
    [Fact]
    public void For_selects_the_matching_palette()
    {
        Assert.Same(ThemePalette.Light, ThemePalette.For(AppTheme.Light));
        Assert.Same(ThemePalette.Dark, ThemePalette.For(AppTheme.Dark));
    }

    // Characterization / regression guard. The window shipped with these exact light colors before
    // it became theme-aware; moving the UI over to this palette must not change the light look.
    // The literal is duplicated on purpose — if someone edits a light color, this disagrees and
    // forces the change to be intentional.
    [Fact]
    public void Light_palette_still_matches_the_colors_the_window_shipped_with()
    {
        var shipped = new ThemePalette
        {
            Background = "#FFFFFF",
            Text = "#1B1B1B",
            SubtleText = "#5F5F5F",
            Accent = "#0067C0",
            AccentHover = "#1976CF",
            AccentPressed = "#005AA8",
            OnAccentText = "#FFFFFF",
            ControlBorder = "#C4C4C4",
            ControlFill = "#FBFBFB",
            ControlHoverFill = "#F0F0F0",
            ControlPressedFill = "#E8E8E8",
            TextBoxBackground = "#FFFFFF",
        };

        Assert.Equal(shipped, ThemePalette.Light);
    }

    [Fact]
    public void The_dark_theme_is_dark_and_the_light_theme_is_light()
    {
        // The whole point of the feature: dark mode must actually be dark, light must stay light.
        Assert.True(ColorMath.RelativeLuminance(ThemePalette.Dark.Background) < 0.2,
            $"dark background {ThemePalette.Dark.Background} is not dark");
        Assert.True(ColorMath.RelativeLuminance(ThemePalette.Light.Background) > 0.8,
            $"light background {ThemePalette.Light.Background} is not light");
    }

    [Theory]
    [InlineData(nameof(AppTheme.Light))]
    [InlineData(nameof(AppTheme.Dark))]
    public void Text_is_readable_against_its_backgrounds_in_both_themes(string themeName)
    {
        var palette = ThemePalette.For(Enum.Parse<AppTheme>(themeName));

        // WCAG AA for normal text is 4.5:1. Body text on the window, and the primary button's
        // label on the accent fill, both have to clear it — otherwise the theme is unreadable.
        ColorMath.AssertContrastAtLeast(4.5, palette.Text, palette.Background, "body text vs background");
        ColorMath.AssertContrastAtLeast(4.5, palette.OnAccentText, palette.Accent, "button label vs accent");
    }

    [Theory]
    [InlineData(nameof(AppTheme.Light))]
    [InlineData(nameof(AppTheme.Dark))]
    public void Every_color_is_a_valid_rrggbb_hex_string(string themeName)
    {
        ColorMath.AssertAllHex(ThemePalette.For(Enum.Parse<AppTheme>(themeName)), themeName);
    }
}

public class MenuPaletteTests
{
    [Fact]
    public void For_selects_the_matching_palette()
    {
        Assert.Same(MenuPalette.Light, MenuPalette.For(AppTheme.Light));
        Assert.Same(MenuPalette.Dark, MenuPalette.For(AppTheme.Dark));
    }

    [Theory]
    [InlineData(nameof(AppTheme.Light))]
    [InlineData(nameof(AppTheme.Dark))]
    public void Every_color_is_a_valid_rrggbb_hex_string(string themeName)
    {
        ColorMath.AssertAllHex(MenuPalette.For(Enum.Parse<AppTheme>(themeName)), themeName);
    }

    [Fact]
    public void The_dark_menu_is_dark_and_the_light_menu_is_light()
    {
        Assert.True(ColorMath.RelativeLuminance(MenuPalette.Dark.Surface) < 0.2,
            $"dark menu surface {MenuPalette.Dark.Surface} is not dark");
        Assert.True(ColorMath.RelativeLuminance(MenuPalette.Light.Surface) > 0.8,
            $"light menu surface {MenuPalette.Light.Surface} is not light");
    }

    // Item labels have to clear WCAG AA both at rest and while the pointer is over them — a hover
    // fill that swallows the label is the classic way a hand-rolled menu renderer goes wrong.
    [Theory]
    [InlineData(nameof(AppTheme.Light))]
    [InlineData(nameof(AppTheme.Dark))]
    public void Item_text_is_readable_at_rest_and_under_the_pointer(string themeName)
    {
        var palette = MenuPalette.For(Enum.Parse<AppTheme>(themeName));

        ColorMath.AssertContrastAtLeast(4.5, palette.Text, palette.Surface, "item text vs surface");
        ColorMath.AssertContrastAtLeast(4.5, palette.Text, palette.HoverFill, "item text vs hover fill");
        ColorMath.AssertContrastAtLeast(4.5, palette.Text, palette.PressedFill, "item text vs pressed fill");
    }

    // Disabled items ("No rooms found") must read as *unavailable* yet still be legible: dimmer than
    // the live labels, but not so dim they vanish into the surface.
    [Theory]
    [InlineData(nameof(AppTheme.Light))]
    [InlineData(nameof(AppTheme.Dark))]
    public void Disabled_text_is_dimmer_than_live_text_but_still_legible(string themeName)
    {
        var palette = MenuPalette.For(Enum.Parse<AppTheme>(themeName));

        double disabled = ColorMath.ContrastRatio(palette.DisabledText, palette.Surface);
        double live = ColorMath.ContrastRatio(palette.Text, palette.Surface);

        Assert.True(disabled < live,
            $"{themeName}: disabled text ({disabled:0.00}:1) is not dimmer than live text ({live:0.00}:1)");
        Assert.True(disabled >= 3.0,
            $"{themeName}: disabled text is only {disabled:0.00}:1 against the surface — too faint to read");
    }

    // The hairline border and the separators are the *only* thing telling the flyout apart from the
    // desktop behind it and one group of items from the next. Each has to differ from the surface
    // (or it's invisible) without turning into a heavy Windows-2000 rule (or it looks dated again).
    [Theory]
    [InlineData(nameof(AppTheme.Light))]
    [InlineData(nameof(AppTheme.Dark))]
    public void The_border_and_separators_are_visible_but_stay_hairlines(string themeName)
    {
        var palette = MenuPalette.For(Enum.Parse<AppTheme>(themeName));

        foreach (var (name, color) in new[] { ("border", palette.Border), ("separator", palette.Separator) })
        {
            double ratio = ColorMath.ContrastRatio(color, palette.Surface);
            Assert.True(ratio >= 1.1, $"{themeName}: {name} {color} is invisible against the surface ({ratio:0.00}:1)");
            Assert.True(ratio <= 2.0, $"{themeName}: {name} {color} is too heavy against the surface ({ratio:0.00}:1)");
        }
    }

    // Hover and pressed are the menu's entire click feedback; if either matches what it replaces,
    // the item stops responding visually.
    [Theory]
    [InlineData(nameof(AppTheme.Light))]
    [InlineData(nameof(AppTheme.Dark))]
    public void Hover_and_pressed_fills_are_distinct_from_the_surface_and_from_each_other(string themeName)
    {
        var palette = MenuPalette.For(Enum.Parse<AppTheme>(themeName));

        Assert.NotEqual(palette.Surface, palette.HoverFill);
        Assert.NotEqual(palette.HoverFill, palette.PressedFill);
    }
}

/// <summary>WCAG color math shared by the palette tests.</summary>
internal static class ColorMath
{
    private static readonly Regex HexColor = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    public static void AssertAllHex(object palette, string themeName)
    {
        foreach (var property in palette.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .Where(p => p.PropertyType == typeof(string)))
        {
            var value = (string)property.GetValue(palette)!;
            Assert.True(HexColor.IsMatch(value), $"{themeName}.{property.Name} = \"{value}\" is not #RRGGBB");
        }
    }

    public static void AssertContrastAtLeast(double minimum, string foreground, string background, string what)
    {
        var ratio = ContrastRatio(foreground, background);
        Assert.True(ratio >= minimum,
            $"{what}: contrast {ratio:0.00}:1 between {foreground} and {background} is below {minimum}:1");
    }

    public static double ContrastRatio(string a, string b)
    {
        double la = RelativeLuminance(a), lb = RelativeLuminance(b);
        double hi = Math.Max(la, lb), lo = Math.Min(la, lb);
        return (hi + 0.05) / (lo + 0.05);
    }

    // WCAG relative luminance from an #RRGGBB string.
    public static double RelativeLuminance(string hex)
    {
        var (r, g, b) = Parse(hex);
        static double Linear(int channel)
        {
            double c = channel / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear(r) + 0.7152 * Linear(g) + 0.0722 * Linear(b);
    }

    private static (int R, int G, int B) Parse(string hex) => (
        Convert.ToInt32(hex.Substring(1, 2), 16),
        Convert.ToInt32(hex.Substring(3, 2), 16),
        Convert.ToInt32(hex.Substring(5, 2), 16));
}
