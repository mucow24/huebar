using System.Drawing.Drawing2D;
using HueBar.Core;

namespace HueBar;

/// <summary>
/// Paints the tray menu the way Windows 11 paints a flyout: a flat surface with a hairline border,
/// a subtle rounded highlight under the pointer, thin inset separators and a stroked chevron for
/// submenus.
///
/// It derives from <see cref="ToolStripRenderer"/> (the bare base) rather than from
/// <see cref="ToolStripProfessionalRenderer"/>, because the professional renderer *is* the dated
/// look we're replacing: the gray image gutter, the gradient blue selection and the 3-D borders all
/// come from its defaults, and overriding them piecemeal leaves the leftovers showing. The base
/// class draws nothing except item text, so everything below is additive.
/// </summary>
internal sealed class FluentMenuRenderer : ToolStripRenderer
{
    /// <summary>Corner radius of the flyout itself, in device-independent pixels (Windows 11 uses 8).</summary>
    private const float SurfaceRadius = 8f;

    /// <summary>Corner radius of the highlight behind an item (Windows 11 uses 4).</summary>
    private const float ItemRadius = 4f;

    /// <summary>How far the highlight is inset from the flyout's left/right edges.</summary>
    private const float HighlightInset = 4f;

    /// <summary>How far a separator stops short of the flyout's edges.</summary>
    private const float SeparatorInset = 10f;

    private MenuPalette _palette;

    public FluentMenuRenderer(MenuPalette palette) => _palette = palette;

    /// <summary>
    /// Swapped when the OS flips between light and dark while the app is running, so the next menu
    /// open paints in the new theme without rebuilding the menu.
    /// </summary>
    public MenuPalette Palette
    {
        get => _palette;
        set => _palette = value;
    }

    private Color Surface => Hex(_palette.Surface);
    private Color TextColor => Hex(_palette.Text);
    private Color DisabledTextColor => Hex(_palette.DisabledText);

    private static Color Hex(string value) => ColorTranslator.FromHtml(value);

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        // Flat fill, no gradient. The rounded corners are cut by the window itself (see
        // FluentMenu.Apply), so painting the full rectangle here is correct.
        e.Graphics.Clear(Surface);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // Inset by half a pixel so the 1px stroke lands *on* the boundary pixel instead of straddling it.
        var bounds = e.AffectedBounds;
        var rect = new RectangleF(bounds.X + 0.5f, bounds.Y + 0.5f, bounds.Width - 1f, bounds.Height - 1f);

        using var path = RoundedRect(rect, Scale(e.ToolStrip, SurfaceRadius));
        using var pen = new Pen(Hex(_palette.Border), 1f);
        g.DrawPath(pen, path);
    }

    /// <summary>The gray gutter down the left of a classic menu. We have no item icons; draw nothing.</summary>
    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
    {
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var item = e.Item;
        if (!item.Selected || !item.Enabled)
            return;

        // A menu item whose submenu is open reports Pressed for as long as the submenu is showing;
        // Windows 11 shows those with the ordinary hover fill and reserves the pressed fill for an
        // actual mouse-down on a leaf item.
        bool hasSubmenu = item is ToolStripMenuItem { HasDropDownItems: true };
        var fill = item.Pressed && !hasSubmenu ? Hex(_palette.PressedFill) : Hex(_palette.HoverFill);

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        float inset = Scale(e.ToolStrip, HighlightInset);
        var rect = new RectangleF(inset, 1f, item.Width - inset * 2f, item.Height - 2f);
        if (rect.Width <= 0 || rect.Height <= 0)
            return;

        using var path = RoundedRect(rect, Scale(e.ToolStrip, ItemRadius));
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, path);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        // The base implementation draws the text (honoring mnemonics, RTL and ellipsis); all we
        // need to change is the color, which the professional renderer would take from SystemColors.
        e.TextColor = e.Item.Enabled ? TextColor : DisabledTextColor;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        if (e.Vertical)
            return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.None;

        float inset = Scale(e.ToolStrip, SeparatorInset);
        float y = (float)Math.Round(e.Item.Height / 2f);
        using var pen = new Pen(Hex(_palette.Separator), 1f);
        g.DrawLine(pen, inset, y, e.Item.Width - inset, y);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        // A stroked chevron (like Segoe Fluent Icons' ChevronRight) instead of the filled triangle
        // the default renderer draws.
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var box = e.ArrowRectangle;
        float cx = box.X + box.Width / 2f;
        float cy = box.Y + box.Height / 2f;
        float reach = Math.Max(3f, box.Height * 0.22f); // half the chevron's height; scales with DPI
        float stroke = Math.Max(1f, reach / 3f);

        bool enabled = e.Item?.Enabled ?? true;
        using var pen = new Pen(enabled ? TextColor : DisabledTextColor, stroke)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        g.DrawLines(pen, new[]
        {
            new PointF(cx - reach * 0.5f, cy - reach),
            new PointF(cx + reach * 0.5f, cy),
            new PointF(cx - reach * 0.5f, cy + reach),
        });
    }

    /// <summary>Converts a 96-DPI design constant to the device pixels this menu is being drawn at.</summary>
    private static float Scale(ToolStrip? toolStrip, float value) =>
        value * ((toolStrip?.DeviceDpi ?? 96) / 96f);

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        var path = new GraphicsPath();
        if (d <= 0)
        {
            path.AddRectangle(r);
            return path;
        }

        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
