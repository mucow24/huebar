using HueBar.Core;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;

namespace HueBar;

/// <summary>
/// Paints a scene's colours into the menu's icon slot: a circle with the scene's colours sweeping
/// across it corner to corner.
///
/// <para>This is content, not chrome, in exactly the sense <c>CLAUDE.md</c> means: WinUI still owns
/// the slot, the row it sits in, its alignment and every metric around it. All that is supplied here
/// is what to draw inside.</para>
///
/// <para>The slot's shape was measured rather than assumed. It is a <c>Viewbox</c> fixed at 16×16
/// that scales its content uniformly, so a wide gradient bar is not available — hand it 64×16 and it
/// comes back 16×4. The swatch is therefore square, and round within that: a circle reads as a
/// deliberate mark at 16px where a square reads as a missing image, and it keeps swatches distinct
/// from the squarer room icons sharing the column.</para>
///
/// <para>Drawing at <see cref="Resolution"/> and letting the Viewbox scale down is free
/// supersampling — it antialiases the circle's edge and the colour boundaries at any display
/// scaling, with none of the DPI plumbing a 16×16 bitmap would need.</para>
/// </summary>
internal static class SceneSwatchIcon
{
    /// <summary>Drawn size. Four times the size the Viewbox will show it at.</summary>
    private const int Resolution = 64;

    /// <summary>
    /// Bitmaps already painted, keyed by the colours that produced them.
    ///
    /// <para>The tray menu is rebuilt from scratch on every open, and every submenu is realised
    /// eagerly, so without this a bridge with 131 scenes paints 131 bitmaps synchronously on the UI
    /// thread before the menu appears — several megabytes of buffer churn on the one code path
    /// deliberately made instant by turning the open animation off.</para>
    ///
    /// <para>Only the <see cref="ImageSource"/> is shared; each item still gets its own
    /// <see cref="ImageIcon"/>, because a <c>UIElement</c> cannot live in two places at once.</para>
    /// </summary>
    private static readonly Dictionary<string, WriteableBitmap> Painted = new(StringComparer.Ordinal);

    /// <summary>
    /// The most colours a swatch shows. Past a handful the bands get too thin to tell apart once
    /// scaled into the 16px slot, so more of them would say less than fewer do.
    /// </summary>
    private const int MaxBands = 5;

    /// <summary>
    /// An icon for <paramref name="swatch"/>, or null when there is nothing to draw — a scene with
    /// no colour the bridge will tell us about gets no icon rather than a black circle.
    /// </summary>
    public static IconElement? For(IReadOnlyList<SwatchColor>? swatch)
    {
        if (swatch is null || swatch.Count == 0)
            return null;

        var bands = SceneSwatch.Bands(swatch, MaxBands);

        var key = string.Join(",", bands.Select(c => $"{c.R:X2}{c.G:X2}{c.B:X2}"));
        if (!Painted.TryGetValue(key, out var bitmap))
        {
            bitmap = Paint(bands);
            Painted[key] = bitmap;
        }

        return new ImageIcon
        {
            Source = bitmap,

            // Stated for the same reason AreaIconGeometry states it: content that measured itself
            // smaller would be scaled up relative to its neighbours in the same column.
            Width = AreaIconGeometry.IconSize,
            Height = AreaIconGeometry.IconSize,
        };
    }

    /// <summary>Drops every painted bitmap. Called when the bridge data is reloaded, so scenes
    /// edited in the Hue app do not keep showing the colours they used to have.</summary>
    public static void Forget() => Painted.Clear();

    private static WriteableBitmap Paint(IReadOnlyList<SwatchColor> bands)
    {
        var bitmap = new WriteableBitmap(Resolution, Resolution);
        var pixels = new byte[Resolution * Resolution * 4];

        const double centre = (Resolution - 1) / 2.0;

        // Half the pixel grid, not half the pixel count: a radius of Resolution/2 around a centre of
        // (Resolution-1)/2 puts the circle half a pixel past every edge, so the swatch would bleed
        // to the very edge of a slot whose other occupants (Material's paths) carry a designed
        // inset. Matching them keeps the column looking evenly sized.
        const double radius = (Resolution - 1) / 2.0;

        // The sweep runs along the (1,1) diagonal, and `x + y` measures position along it. Its range
        // *inside the circle* is not [0, 2·(Res-1)] — the extremes of that live in the corners, which
        // the circle does not cover. Moving a distance d along the unit diagonal changes x+y by d·√2,
        // so within the disk x+y stays inside centre·2 ± radius·√2. Normalising across that span
        // rather than the bounding box gives every band an equal slice of the diagonal, so the outer
        // colours are stripes the same width as the middle ones instead of corner slivers.
        const double diagonalHalf = radius * 1.4142135623730951;
        const double diagonalStart = (2.0 * centre) - diagonalHalf;
        const double diagonalSpan = 2.0 * diagonalHalf;

        for (int y = 0; y < Resolution; y++)
        {
            for (int x = 0; x < Resolution; x++)
            {
                double dx = x - centre;
                double dy = y - centre;
                if (Math.Sqrt((dx * dx) + (dy * dy)) > radius)
                    continue; // outside the circle: left transparent

                double along = ((x + y) - diagonalStart) / diagonalSpan;
                int index = (int)(Math.Clamp(along, 0, 1) * bands.Count);
                var color = bands[Math.Min(index, bands.Count - 1)];

                int offset = ((y * Resolution) + x) * 4;
                pixels[offset + 0] = color.B; // BGRA8, premultiplied — opaque, so no premultiply
                pixels[offset + 1] = color.G;
                pixels[offset + 2] = color.R;
                pixels[offset + 3] = 0xFF;
            }
        }

        using var stream = bitmap.PixelBuffer.AsStream();
        stream.Write(pixels, 0, pixels.Length);
        bitmap.Invalidate();
        return bitmap;
    }
}
