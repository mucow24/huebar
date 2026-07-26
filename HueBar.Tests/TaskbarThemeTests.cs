using HueBar.Core;

namespace HueBar.Tests;

public class TaskbarThemeTests
{
    [Theory]
    [InlineData(1, TaskbarTone.Light)]      // light taskbar -> draw a dark icon
    [InlineData(0, TaskbarTone.Dark)]
    [InlineData(null, TaskbarTone.Dark)]    // key absent
    [InlineData(2, TaskbarTone.Dark)]       // unexpected number
    [InlineData("1", TaskbarTone.Dark)]     // unexpected type: a string, not a DWORD
    public void FromRegistryValue_maps_the_system_uses_light_theme_dword(object? raw, TaskbarTone expected)
    {
        Assert.Equal(expected, TaskbarTheme.FromRegistryValue(raw));
    }

    [Fact]
    public void An_unreadable_preference_assumes_a_dark_taskbar()
    {
        // Guessing wrong is not symmetric: Windows ships dark by default, so assuming dark keeps
        // the icon visible for most users when the value can't be read at all.
        Assert.Equal(TaskbarTone.Dark, TaskbarTheme.FromRegistryValue(null));
    }
}

public class TrayIconPaletteTests
{
    /// <summary>Perceived brightness, 0 (black) to 1 (white), from an #RRGGBB string.</summary>
    private static double Luminance(string hex)
    {
        int r = Convert.ToInt32(hex.Substring(1, 2), 16);
        int g = Convert.ToInt32(hex.Substring(3, 2), 16);
        int b = Convert.ToInt32(hex.Substring(5, 2), 16);
        return (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0;
    }

    [Fact]
    public void The_bulb_is_dark_on_a_light_taskbar()
    {
        // The original bug: a white bulb was drawn regardless, so on the light theme the icon was
        // white-on-near-white and effectively invisible.
        Assert.True(Luminance(TrayIconPalette.Body(TaskbarTone.Light)) < 0.2,
            $"body {TrayIconPalette.Body(TaskbarTone.Light)} is not dark enough for a light taskbar");
    }

    [Fact]
    public void The_bulb_is_light_on_a_dark_taskbar()
    {
        Assert.True(Luminance(TrayIconPalette.Body(TaskbarTone.Dark)) > 0.8,
            $"body {TrayIconPalette.Body(TaskbarTone.Dark)} is not light enough for a dark taskbar");
    }

    [Theory]
    [InlineData(nameof(TaskbarTone.Light))]
    [InlineData(nameof(TaskbarTone.Dark))]
    public void The_edge_contrasts_with_the_body_so_the_silhouette_reads(string toneName)
    {
        var tone = Enum.Parse<TaskbarTone>(toneName);

        double gap = Math.Abs(Luminance(TrayIconPalette.Body(tone)) - Luminance(TrayIconPalette.Edge(tone)));
        Assert.True(gap > 0.5, $"{toneName}: body and edge are too close in brightness ({gap:F2})");
    }

    [Fact]
    public void The_two_tones_are_actually_different()
    {
        // Guards the whole point: if these ever collapse to the same value the icon has silently
        // stopped adapting and we are back to the original bug.
        Assert.NotEqual(TrayIconPalette.Body(TaskbarTone.Light), TrayIconPalette.Body(TaskbarTone.Dark));
    }
}
