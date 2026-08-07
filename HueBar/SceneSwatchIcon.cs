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
    /// <summary>Drawn size. Four times the 16×16 the Viewbox will show it at.</summary>
    private const int Resolution = 64;

    /// <summary>
    /// The most colours a swatch shows. Beyond this the bands are thinner than a pixel once scaled
    /// to 16, so they blur into each other and say less than fewer bands would.
    /// </summary>
    private const int MaxBands = 4;

    /// <summary>
    /// An icon for <paramref name="swatch"/>, or null when there is nothing to draw — a scene with
    /// no colour the bridge will tell us about gets no icon rather than a black circle.
    /// </summary>
    public static IconElement? For(IReadOnlyList<SwatchColor>? swatch)
    {
        if (swatch is null || swatch.Count == 0)
            return null;

        var bands = swatch.Count <= MaxBands ? swatch : Spread(swatch, MaxBands);

        return new ImageIcon
        {
            Source = Paint(bands),

            // Stated for the same reason AreaIconGeometry states it: content that measured itself
            // smaller would be scaled up relative to its neighbours in the same column.
            Width = 16,
            Height = 16,
        };
    }

    /// <summary>
    /// <paramref name="count"/> colours spread evenly across <paramref name="swatch"/>, so a
    /// six-colour palette shows its range rather than just its first few entries.
    /// </summary>
    private static IReadOnlyList<SwatchColor> Spread(IReadOnlyList<SwatchColor> swatch, int count)
    {
        var picked = new List<SwatchColor>(count);
        for (int i = 0; i < count; i++)
            picked.Add(swatch[(int)((long)i * swatch.Count / count)]);
        return picked;
    }

    private static WriteableBitmap Paint(IReadOnlyList<SwatchColor> bands)
    {
        var bitmap = new WriteableBitmap(Resolution, Resolution);
        var pixels = new byte[Resolution * Resolution * 4];

        const double centre = (Resolution - 1) / 2.0;
        const double radius = Resolution / 2.0;

        for (int y = 0; y < Resolution; y++)
        {
            for (int x = 0; x < Resolution; x++)
            {
                double dx = x - centre;
                double dy = y - centre;
                if (Math.Sqrt((dx * dx) + (dy * dy)) > radius)
                    continue; // outside the circle: left transparent

                // Corner to corner. Normalised across the full diagonal so the sweep spans the
                // whole circle rather than running out before the far edge.
                double along = (x + y) / (2.0 * (Resolution - 1));
                var color = bands[Math.Min((int)(along * bands.Count), bands.Count - 1)];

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
