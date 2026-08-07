namespace HueBar.Core;

/// <summary>What activating a menu item should do. The UI layer translates these into calls;
/// keeping them as data is what lets the menu's shape be tested without a toolkit.</summary>
public enum TrayCommand
{
    ActivateScene,
    TurnAreaOff,
    Refresh,
    OpenSettings,
    Exit,
}

/// <summary>One entry in the tray menu.</summary>
public abstract record TrayMenuNode;

/// <summary>A clickable entry.</summary>
/// <param name="Text">The label, exactly as it should appear. No escaping is applied — see
/// <see cref="TrayMenuModel"/>.</param>
/// <param name="Command">What to do when it is activated.</param>
/// <param name="SceneId">Target scene, for <see cref="TrayCommand.ActivateScene"/>. A v2 scene is
/// recalled by addressing the scene itself — it already knows which area it belongs to — so no area
/// id accompanies it.</param>
/// <param name="GroupedLightId">Target <c>grouped_light</c> service, for
/// <see cref="TrayCommand.TurnAreaOff"/>. Distinct from the area's own id.</param>
/// <param name="Swatch">The scene's colours, for the icon slot ahead of the label. Empty for
/// everything that is not a scene, and for scenes the bridge gives no palette for.</param>
public sealed record TrayMenuItem(
    string Text,
    TrayCommand Command,
    string? SceneId = null,
    string? GroupedLightId = null,
    IReadOnlyList<SwatchColor>? Swatch = null) : TrayMenuNode;

/// <summary>A non-clickable entry that just states something ("No rooms found").</summary>
public sealed record TrayMenuLabel(string Text) : TrayMenuNode;

/// <summary>A rule between groups of entries.</summary>
public sealed record TrayMenuSeparator : TrayMenuNode;

/// <summary>An entry that opens a submenu.</summary>
/// <param name="Icon">Icon to show ahead of the text. Named rather than encoded so this stays free
/// of font and path details — see <see cref="AreaIcon"/>. Never absent: an unclassified area falls
/// back to <see cref="AreaIcon.LightGroup"/> rather than to nothing, so the icon column stays
/// aligned down the whole menu.</param>
public sealed record TrayMenuSubmenu(
    string Text,
    IReadOnlyList<TrayMenuNode> Items,
    AreaIcon Icon) : TrayMenuNode;

/// <summary>
/// Builds the shape of the tray menu from the app's current state. This is pure data: no toolkit
/// types, so the menu's structure is unit-testable headlessly and the UI layer's only job is to
/// project these nodes onto real <c>MenuFlyout</c> items.
///
/// Labels are emitted verbatim. Win32 and WinForms menus treat <c>&amp;</c> as a mnemonic marker and
/// need it doubled to display literally; XAML menus do not, and doubling it there would show the
/// user a stray second ampersand. An area called <c>Mum &amp; Dad's</c> must arrive at the flyout
/// exactly as written.
/// </summary>
public static class TrayMenuModel
{
    public static IReadOnlyList<TrayMenuNode> Build(bool isConnected, IReadOnlyList<Area> areas)
    {
        var nodes = new List<TrayMenuNode>();

        if (!isConnected)
        {
            // Areas may still be cached from before the bridge was forgotten; without a bridge
            // none of them can be actuated, so the menu offers only the way back to settings.
            nodes.Add(new TrayMenuLabel("Not connected to a bridge"));
            nodes.Add(new TrayMenuSeparator());
            nodes.Add(new TrayMenuItem("Connect to bridge…", TrayCommand.OpenSettings));
        }
        else if (areas.Count == 0)
        {
            nodes.Add(new TrayMenuLabel("No rooms found"));
            nodes.Add(new TrayMenuSeparator());
            nodes.Add(new TrayMenuItem("Refresh", TrayCommand.Refresh));
            nodes.Add(new TrayMenuItem("Settings…", TrayCommand.OpenSettings));
        }
        else
        {
            foreach (var area in areas)
                nodes.Add(BuildArea(area));

            nodes.Add(new TrayMenuSeparator());
            nodes.Add(new TrayMenuItem("Refresh rooms & scenes", TrayCommand.Refresh));
            nodes.Add(new TrayMenuItem("Settings…", TrayCommand.OpenSettings));
        }

        nodes.Add(new TrayMenuSeparator());
        nodes.Add(new TrayMenuItem("Exit", TrayCommand.Exit));
        return nodes;
    }

    private static TrayMenuSubmenu BuildArea(Area area)
    {
        var items = new List<TrayMenuNode>();

        if (area.Scenes.Count == 0)
            items.Add(new TrayMenuLabel("No scenes"));
        else
            foreach (var scene in area.Scenes)
                items.Add(new TrayMenuItem(
                    scene.Name, TrayCommand.ActivateScene, SceneId: scene.Id, Swatch: scene.Swatch));

        // "All off" closes every area submenu, so an area can be switched off even when the bridge
        // reports no scenes for it — but only when there is something to address it to. An area
        // with no grouped_light service has no handle for switching it, and offering a control that
        // cannot be sent anywhere would be worse than omitting it.
        if (area.GroupedLightId is { } groupedLightId)
        {
            items.Add(new TrayMenuSeparator());
            items.Add(new TrayMenuItem("All off", TrayCommand.TurnAreaOff, GroupedLightId: groupedLightId));
        }

        return new TrayMenuSubmenu(area.Name, items, AreaIconMapper.ForArea(area));
    }
}
