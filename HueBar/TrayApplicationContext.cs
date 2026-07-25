using System.Reflection;
using HueBar.Core;

namespace HueBar;

/// <summary>
/// Owns the tray icon and its lifecycle. Builds the room/scene menu on demand from cached
/// bridge data, refreshes that data in the background, and routes scene clicks to the bridge.
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly FluentMenuRenderer _renderer;
    private readonly Font _menuFont = FluentMenu.CreateFont();
    private readonly HueClient _hue = new();

    private AppSettings _settings;
    private AppTheme _theme;
    private List<Room> _rooms = new();
    private SettingsForm? _settingsForm;
    private bool _refreshing;

    public TrayApplicationContext()
    {
        _settings = AppSettings.Load();

        _theme = SystemThemeReader.Current();
        _renderer = new FluentMenuRenderer(MenuPalette.For(_theme));

        _menu = new ContextMenuStrip();
        FluentMenu.Apply(_menu, _renderer, _menuFont);
        _menu.Opening += (_, _) =>
        {
            // Show the menu immediately from cached data, then refresh in the background
            // so the *next* open reflects any rooms/scenes changed in the Hue app.
            ApplyCurrentTheme();
            BuildMenu();
            _ = RefreshInBackgroundAsync();
        };

        _notifyIcon = new NotifyIcon
        {
            Icon = IconFactory.CreateBulbIcon(),
            Text = "HueBar — Philips Hue control",
            Visible = true,
            ContextMenuStrip = _menu,
        };

        // Right-click shows the menu natively; mirror that on left-click for one-click access.
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ShowMenuAtCursor();
        };

        if (_settings.IsConnected)
            _ = RefreshInBackgroundAsync();
        else
            ShowSettings(); // First run: guide the user to connect.
    }

    /// <summary>Reuses NotifyIcon's own menu-display so the menu dismisses correctly on click-away.</summary>
    private void ShowMenuAtCursor()
    {
        var method = typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
        method?.Invoke(_notifyIcon, null);
    }

    /// <summary>
    /// Repaints the menu in the OS's current light/dark preference. The user can flip the system
    /// theme while the app sits in the tray, and the menu is rebuilt on every open anyway, so this
    /// is the natural place to notice.
    /// </summary>
    private void ApplyCurrentTheme()
    {
        var current = SystemThemeReader.Current();
        if (current == _theme)
            return;

        _theme = current;
        _renderer.Palette = MenuPalette.For(current);
        FluentMenu.Recolor(_menu, _renderer);
        // Submenus are rebuilt (and reconfigured) by BuildMenu on every open, so they follow along.
    }

    private void BuildMenu()
    {
        ClearMenu();

        if (!_settings.IsConnected)
        {
            _menu.Items.Add(FluentMenu.Label("Not connected to a bridge"));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(FluentMenu.Item("Connect to bridge…", (_, _) => ShowSettings()));
        }
        else if (_rooms.Count == 0)
        {
            _menu.Items.Add(FluentMenu.Label("No rooms found"));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(FluentMenu.Item("Refresh", async (_, _) => await RefreshRoomsAsync()));
            _menu.Items.Add(FluentMenu.Item("Settings…", (_, _) => ShowSettings()));
        }
        else
        {
            foreach (var room in _rooms)
                _menu.Items.Add(BuildRoomItem(room));

            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(FluentMenu.Item("Refresh rooms & scenes", async (_, _) => await RefreshRoomsAsync()));
            _menu.Items.Add(FluentMenu.Item("Settings…", (_, _) => ShowSettings()));
        }

        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(FluentMenu.Item("Exit", (_, _) => ExitApp()));
    }

    /// <summary>
    /// Empties the menu, disposing what was there. Every open rebuilds the items, and each room item
    /// owns a submenu (a window with a handle of its own), so dropping them without disposing would
    /// leak a handle per room per open.
    /// </summary>
    private void ClearMenu()
    {
        var previous = _menu.Items.Cast<ToolStripItem>().ToArray();
        _menu.Items.Clear();
        foreach (var item in previous)
            item.Dispose();
    }

    private ToolStripMenuItem BuildRoomItem(Room room)
    {
        var roomItem = FluentMenu.Submenu(room.Name, _renderer, _menuFont);

        if (room.Scenes.Count == 0)
        {
            roomItem.DropDownItems.Add(FluentMenu.Label("No scenes"));
        }
        else
        {
            foreach (var scene in room.Scenes)
            {
                // Capture by local to avoid the closed-over-loop-variable trap.
                var r = room;
                var sc = scene;
                roomItem.DropDownItems.Add(FluentMenu.Item(scene.Name, async (_, _) => await ActivateAsync(r, sc)));
            }
        }

        // "All off" at the bottom of every room, to switch the whole room off.
        roomItem.DropDownItems.Add(new ToolStripSeparator());
        var roomForOff = room;
        roomItem.DropDownItems.Add(FluentMenu.Item("All off", async (_, _) => await TurnRoomOffAsync(roomForOff)));

        return roomItem;
    }

    private async Task ActivateAsync(Room room, SceneRef scene)
    {
        var bridge = _settings.ActiveBridge;
        if (bridge is not { IsUsable: true })
            return;
        try
        {
            bool ok = await _hue.ActivateSceneAsync(bridge.BridgeIp, bridge.Username, room.Id, scene.Id);
            if (!ok)
                Notify($"Couldn't activate \"{scene.Name}\".", ToolTipIcon.Warning);
        }
        catch (Exception ex)
        {
            Notify($"Error activating \"{scene.Name}\": {ex.Message}", ToolTipIcon.Error);
        }
    }

    private async Task TurnRoomOffAsync(Room room)
    {
        var bridge = _settings.ActiveBridge;
        if (bridge is not { IsUsable: true })
            return;
        try
        {
            bool ok = await _hue.TurnGroupOffAsync(bridge.BridgeIp, bridge.Username, room.Id);
            if (!ok)
                Notify($"Couldn't turn off \"{room.Name}\".", ToolTipIcon.Warning);
        }
        catch (Exception ex)
        {
            Notify($"Error turning off \"{room.Name}\": {ex.Message}", ToolTipIcon.Error);
        }
    }

    /// <summary>
    /// Opportunistic refresh (startup, every menu open): skips if one is already running, and
    /// fails silently — the menu still works from cached data, and a balloon on every open while
    /// the bridge is off would just be noise. The explicit "Refresh" menu items report failures.
    /// </summary>
    private async Task RefreshInBackgroundAsync()
    {
        if (_refreshing || !_settings.IsConnected)
            return;
        _refreshing = true;
        try
        {
            await RefreshRoomsAsync(notifyOnFailure: false);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private async Task RefreshRoomsAsync(bool notifyOnFailure = true)
    {
        var bridge = _settings.ActiveBridge;
        if (bridge is not { IsUsable: true })
            return;
        try
        {
            var groups = await _hue.GetGroupsAsync(bridge.BridgeIp, bridge.Username);
            var scenes = await _hue.GetScenesAsync(bridge.BridgeIp, bridge.Username);
            _rooms = RoomSceneMapper.BuildRooms(groups, scenes, _settings.IncludeZones);
        }
        catch (Exception ex)
        {
            if (notifyOnFailure)
                Notify($"Failed to load rooms: {ex.Message}", ToolTipIcon.Error);
        }
    }

    private void ShowSettings()
    {
        if (_settingsForm is { IsDisposed: false })
        {
            _settingsForm.Activate();
            return;
        }

        _settingsForm = new SettingsForm(_hue, _settings);
        _settingsForm.FormClosed += async (_, _) =>
        {
            _settingsForm = null;
            // Settings may have changed (new pairing); reload and refresh the menu data.
            _settings = AppSettings.Load();
            if (_settings.IsConnected)
                await RefreshRoomsAsync();
        };
        _settingsForm.Show();
        _settingsForm.Activate();
    }

    private void Notify(string message, ToolTipIcon icon) =>
        _notifyIcon.ShowBalloonTip(3000, "HueBar", message, icon);

    private void ExitApp()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        ExitThread();
    }

    // Runs once the message loop has ended, so the menu isn't torn down underneath the click that
    // asked to exit.
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _menu.Dispose();
            _menuFont.Dispose();
            _notifyIcon.Dispose();
        }
        base.Dispose(disposing);
    }
}
