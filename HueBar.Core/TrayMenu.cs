namespace HueBar.Core;

/// <summary>What activating a menu item should do. The UI layer translates these into calls;
/// keeping them as data is what lets the menu's shape be tested without a toolkit.</summary>
public enum TrayCommand
{
    ActivateScene,
    TurnRoomOff,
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
/// <param name="RoomId">Target room, for <see cref="TrayCommand.ActivateScene"/> and
/// <see cref="TrayCommand.TurnRoomOff"/>.</param>
/// <param name="SceneId">Target scene, for <see cref="TrayCommand.ActivateScene"/>.</param>
public sealed record TrayMenuItem(
    string Text,
    TrayCommand Command,
    string? RoomId = null,
    string? SceneId = null) : TrayMenuNode;

/// <summary>A non-clickable entry that just states something ("No rooms found").</summary>
public sealed record TrayMenuLabel(string Text) : TrayMenuNode;

/// <summary>A rule between groups of entries.</summary>
public sealed record TrayMenuSeparator : TrayMenuNode;

/// <summary>An entry that opens a submenu.</summary>
/// <param name="Icon">Icon to show ahead of the text. Named rather than encoded so this stays free
/// of font and path details — see <see cref="RoomIcon"/>. Never absent: an unclassified room falls
/// back to <see cref="RoomIcon.LightGroup"/> rather than to nothing, so the icon column stays
/// aligned down the whole menu.</param>
public sealed record TrayMenuSubmenu(
    string Text,
    IReadOnlyList<TrayMenuNode> Items,
    RoomIcon Icon) : TrayMenuNode;

/// <summary>
/// Builds the shape of the tray menu from the app's current state. This is pure data: no toolkit
/// types, so the menu's structure is unit-testable headlessly and the UI layer's only job is to
/// project these nodes onto real <c>MenuFlyout</c> items.
///
/// Labels are emitted verbatim. Win32 and WinForms menus treat <c>&amp;</c> as a mnemonic marker and
/// need it doubled to display literally; XAML menus do not, and doubling it there would show the
/// user a stray second ampersand. A room called <c>Mum &amp; Dad's</c> must arrive at the flyout
/// exactly as written.
/// </summary>
public static class TrayMenuModel
{
    public static IReadOnlyList<TrayMenuNode> Build(bool isConnected, IReadOnlyList<Room> rooms)
    {
        var nodes = new List<TrayMenuNode>();

        if (!isConnected)
        {
            // Rooms may still be cached from before the bridge was forgotten; without a bridge
            // none of them can be actuated, so the menu offers only the way back to settings.
            nodes.Add(new TrayMenuLabel("Not connected to a bridge"));
            nodes.Add(new TrayMenuSeparator());
            nodes.Add(new TrayMenuItem("Connect to bridge…", TrayCommand.OpenSettings));
        }
        else if (rooms.Count == 0)
        {
            nodes.Add(new TrayMenuLabel("No rooms found"));
            nodes.Add(new TrayMenuSeparator());
            nodes.Add(new TrayMenuItem("Refresh", TrayCommand.Refresh));
            nodes.Add(new TrayMenuItem("Settings…", TrayCommand.OpenSettings));
        }
        else
        {
            foreach (var room in rooms)
                nodes.Add(BuildRoom(room));

            nodes.Add(new TrayMenuSeparator());
            nodes.Add(new TrayMenuItem("Refresh rooms & scenes", TrayCommand.Refresh));
            nodes.Add(new TrayMenuItem("Settings…", TrayCommand.OpenSettings));
        }

        nodes.Add(new TrayMenuSeparator());
        nodes.Add(new TrayMenuItem("Exit", TrayCommand.Exit));
        return nodes;
    }

    private static TrayMenuSubmenu BuildRoom(Room room)
    {
        var items = new List<TrayMenuNode>();

        if (room.Scenes.Count == 0)
            items.Add(new TrayMenuLabel("No scenes"));
        else
            foreach (var scene in room.Scenes)
                items.Add(new TrayMenuItem(scene.Name, TrayCommand.ActivateScene, room.Id, scene.Id));

        // "All off" closes every room submenu, so a room can be switched off even when the bridge
        // reports no scenes for it.
        items.Add(new TrayMenuSeparator());
        items.Add(new TrayMenuItem("All off", TrayCommand.TurnRoomOff, room.Id));

        return new TrayMenuSubmenu(room.Name, items, RoomIconMapper.ForRoom(room));
    }
}
