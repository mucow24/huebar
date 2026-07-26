using System.Runtime.InteropServices;
using HueBar.Core;

namespace HueBar;

/// <summary>
/// Builds the Windows 11-style flyouts the tray menu is made of: no icon gutter, generous row
/// height, the modern UI font, rounded window corners and a drop shadow. Pair it with
/// <see cref="FluentMenuRenderer"/>, which paints what's inside.
/// </summary>
internal static class FluentMenu
{
    /// <summary>Design height of a menu row at 96 DPI. Windows 11 uses ~32px; WinForms defaults to ~22.</summary>
    private const int RowHeight = 32;

    /// <summary>Left/right text inset inside a row, at 96 DPI.</summary>
    private const int RowTextInset = 10;

    /// <summary>
    /// Configures a flyout (the context menu itself, or any submenu) and hands it the renderer.
    /// Safe to call more than once on the same menu.
    /// </summary>
    public static void Apply(ToolStripDropDownMenu menu, FluentMenuRenderer renderer, Font font)
    {
        menu.Renderer = renderer;
        menu.Font = font;
        Recolor(menu, renderer);

        // The icon gutter and the check column are the two widest tells of a pre-Fluent menu, and
        // this menu has neither icons nor checkmarks.
        menu.ShowImageMargin = false;
        menu.ShowCheckMargin = false;

        // Old-style yellow tooltips over menu items; nothing modern shows these.
        menu.ShowItemToolTips = false;

        menu.DropShadowEnabled = true;
        menu.Padding = new Padding(0, 4, 0, 4); // breathing room above the first row / below the last

        menu.HandleCreated += (_, _) => RoundCorners(menu.Handle);
        if (menu.IsHandleCreated)
            RoundCorners(menu.Handle);
    }

    /// <summary>
    /// Repaints an already-configured flyout in the renderer's current palette — used when the OS
    /// theme changes under a menu we've already set up, so we don't re-run (and re-subscribe) the
    /// rest of <see cref="Apply"/>.
    /// </summary>
    public static void Recolor(ToolStripDropDownMenu menu, FluentMenuRenderer renderer)
    {
        menu.BackColor = ColorTranslator.FromHtml(renderer.Palette.Surface);
        menu.ForeColor = ColorTranslator.FromHtml(renderer.Palette.Text);
    }

    /// <summary>A clickable row.</summary>
    public static ToolStripMenuItem Item(string text, EventHandler? onClick = null)
    {
        var item = new FluentMenuItem(MenuText.Escape(text));
        if (onClick is not null)
            item.Click += onClick;
        return item;
    }

    /// <summary>A row that only states something ("No rooms found"); painted in the disabled color.</summary>
    public static ToolStripMenuItem Label(string text) =>
        new FluentMenuItem(MenuText.Escape(text)) { Enabled = false };

    /// <summary>
    /// A row that opens a submenu. The submenu is configured here so it matches the parent flyout —
    /// each submenu is its own window with its own renderer and corners.
    /// </summary>
    public static ToolStripMenuItem Submenu(string text, FluentMenuRenderer renderer, Font font)
    {
        var item = new FluentMenuItem(MenuText.Escape(text));
        Apply((ToolStripDropDownMenu)item.DropDown, renderer, font);
        return item;
    }

    /// <summary>
    /// The UI font Windows 11 uses for menus, falling back through Segoe UI to whatever the system
    /// menu font is. The fallback matters: <see cref="Font"/>'s constructor silently substitutes a
    /// generic (very 1998-looking) face for an unknown family name rather than failing, so we check
    /// the family is actually installed instead of just naming it.
    /// </summary>
    public static Font CreateFont()
    {
        foreach (var family in new[] { "Segoe UI Variable Text", "Segoe UI" })
        {
            if (IsInstalled(family))
                return new Font(family, 10f, FontStyle.Regular, GraphicsUnit.Point);
        }
        return (Font)(SystemFonts.MenuFont ?? SystemFonts.DefaultFont).Clone();
    }

    private static bool IsInstalled(string family)
    {
        try
        {
            using var installed = new System.Drawing.Text.InstalledFontCollection();
            return installed.Families.Any(f => f.Name.Equals(family, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }

    // Windows 11 rounds top-level windows, but a WinForms drop-down opts out by default and stays
    // square. Asking DWM for round corners is a no-op on Windows 10 and earlier (the attribute is
    // unknown there), which leaves those versions with the flat modern palette and square corners.
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_ROUND = 2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int pvAttribute, int cbAttribute);

    private static void RoundCorners(IntPtr hwnd)
    {
        try
        {
            int preference = DWMWA_ROUND;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
        }
        catch
        {
            // dwmapi unavailable: keep square corners.
        }
    }

    /// <summary>
    /// A menu row sized like a Windows 11 one. WinForms sizes rows to the text plus a couple of
    /// pixels, which is what makes a stock menu look cramped and dated, so the row claims a minimum
    /// height (and a little trailing width) of its own.
    /// </summary>
    private sealed class FluentMenuItem : ToolStripMenuItem
    {
        public FluentMenuItem(string text) : base(text)
        {
            Padding = new Padding(RowTextInset, 0, RowTextInset, 0);
        }

        public override Size GetPreferredSize(Size constrainingSize)
        {
            var size = base.GetPreferredSize(constrainingSize);
            int dpi = Owner?.DeviceDpi ?? 96;
            size.Height = Math.Max(size.Height, RowHeight * dpi / 96);
            return size;
        }
    }
}
