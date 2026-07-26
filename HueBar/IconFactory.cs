using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using HueBar.Core;

namespace HueBar;

/// <summary>
/// Draws the tray icon at runtime so the app ships no binary image asset. Produces a raw
/// <c>HICON</c> because that is what <c>Shell_NotifyIcon</c> takes; the caller owns the handle and
/// must destroy it (see <see cref="TrayIcon"/>).
///
/// The polarity is the caller's to supply. Windows themes the app's menu and windows by itself,
/// but a notification-area icon is a bitmap the app hands to the shell, so nothing inverts it when
/// the taskbar switches between light and dark — the app has to redraw it. See
/// <see cref="TaskbarTheme"/>.
/// </summary>
internal static class IconFactory
{
    private const int SM_CXSMICON = 49;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int index, uint dpi);

    /// <summary>
    /// A lightbulb silhouette drawn to contrast with the taskbar. Rasterized at the shell's
    /// small-icon size <em>for the given DPI</em> rather than a fixed 64px, so the shell never has
    /// to resample it.
    /// </summary>
    /// <param name="tone">What the taskbar looks like, not what the app theme is.</param>
    /// <param name="dpi">DPI of the monitor the taskbar is on.</param>
    public static IntPtr CreateBulbIcon(TaskbarTone tone, uint dpi)
    {
        // GetSystemMetrics reports the primary monitor's scaling; in a PerMonitorV2 process that is
        // the wrong answer on a secondary display with different scaling.
        int size = dpi > 0 ? GetSystemMetricsForDpi(SM_CXSMICON, dpi) : 0;
        if (size <= 0)
            size = GetSystemMetrics(SM_CXSMICON);
        if (size <= 0)
            size = 16;

        // Draw at 4x and let GDI+ downsample: the strokes here are sub-pixel at 16px, and
        // supersampling keeps them from disappearing entirely.
        const int Supersample = 4;
        using var large = Render(size * Supersample, tone);
        using var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            g.DrawImage(large, new Rectangle(0, 0, size, size));
        }

        return bmp.GetHicon();
    }

    private static Bitmap Render(int size, TaskbarTone tone)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        float s = size;

        // Inverted against the taskbar: a white bulb on a light taskbar is what made the old icon
        // effectively invisible. The polarity rule itself lives in Core, where it is tested.
        Color body = Parse(TrayIconPalette.Body(tone));
        Color edge = Parse(TrayIconPalette.Edge(tone), alpha: 160);

        using var white = new SolidBrush(body);
        using var outline = new Pen(edge, Math.Max(1f, s / 40f));
        using var thread = new Pen(Color.FromArgb(170, edge.R, edge.G, edge.B), Math.Max(1f, s / 40f));

        // Glass bulb.
        var glass = new RectangleF(s * 0.20f, s * 0.08f, s * 0.60f, s * 0.60f);
        g.FillEllipse(white, glass);
        g.DrawEllipse(outline, glass);

        // Screw base.
        float bw = s * 0.30f, bx = (s - bw) / 2f;
        var baseRect = new RectangleF(bx, s * 0.60f, bw, s * 0.22f);
        using (var basePath = RoundedRect(baseRect, s * 0.04f))
        {
            g.FillPath(white, basePath);
            g.DrawPath(outline, basePath);
        }

        // Two thread grooves.
        g.DrawLine(thread, bx + s * 0.02f, s * 0.67f, bx + bw - s * 0.02f, s * 0.67f);
        g.DrawLine(thread, bx + s * 0.02f, s * 0.74f, bx + bw - s * 0.02f, s * 0.74f);

        // Contact tip.
        float tw = s * 0.14f, tx = (s - tw) / 2f;
        var tip = new RectangleF(tx, s * 0.80f, tw, s * 0.08f);
        using var tipPath = RoundedRect(tip, s * 0.03f);
        g.FillPath(white, tipPath);
        g.DrawPath(outline, tipPath);

        return bmp;
    }

    private static Color Parse(string hex, int alpha = 255)
    {
        var rgb = ColorTranslator.FromHtml(hex);
        return Color.FromArgb(alpha, rgb.R, rgb.G, rgb.B);
    }

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = radius * 2f;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
