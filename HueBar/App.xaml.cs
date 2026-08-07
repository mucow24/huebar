using HueBar.Core;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Windows.Graphics;

namespace HueBar;

/// <summary>
/// Owns the tray icon and the app's lifetime. Builds the room/scene menu on demand from cached
/// bridge data, refreshes that data in the background, and routes scene clicks to the bridge.
///
/// The menu's <em>shape</em> is decided by <see cref="TrayMenuModel"/> in HueBar.Core (and unit
/// tested there); this class only supplies the state it is built from and executes what the user
/// picks.
/// </summary>
public partial class App : Application
{
    /// <summary>Which bridge is expected at which address. Consulted from inside the TLS handshake,
    /// so it has to be populated before the first request goes out.</summary>
    private readonly BridgeTrustRegistry _trust = new();

    private readonly HueClient _hue;

    private TrayIcon? _tray;
    private AppSettings _settings = null!;
    private List<Room> _rooms = new();
    private SettingsWindow? _settingsWindow;
    private bool _refreshing;

    public App()
    {
        InitializeComponent();
        _hue = new HueClient(_trust);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _settings = AppSettings.Load();
        BridgeDirectory.SyncTrust(_settings, _trust);

        // Opens the connect pane directly (handy for reconnecting, and for checking the dialog
        // layout in isolation): HueBar.exe --settings
        bool settingsOnly = Environment.GetCommandLineArgs()
            .Any(a => string.Equals(a, "--settings", StringComparison.OrdinalIgnoreCase));

        if (settingsOnly)
        {
            // Deliberately exempt from the single-instance gate below: this is an explicit,
            // short-lived window, and gating it would make it silently do nothing while the tray
            // is running.
            ShowSettings(exitWhenClosed: true);
            return;
        }

        // Two tray instances would mean two identical icons and two last-write-wins writers of
        // settings.json; let the first instance keep the tray and drop this one.
        if (!AppInstance.FindOrRegisterForKey("HueBar.Tray").IsCurrent)
        {
            Exit();
            return;
        }

        _tray = new TrayIcon("HueBar — Philips Hue control");
        // Right-click, the Menu key and Shift+F10 all arrive here; mirror it on left-click (and
        // Enter/Space) for one-click access.
        _tray.ContextMenuRequested += ShowMenu;
        _tray.Selected += ShowMenu;

        if (_settings.IsConnected)
            _ = RefreshInBackgroundAsync();
        else
            ShowSettings(); // First run: guide the user to connect.
    }

    private void ShowMenu(PointInt32 anchorPoint)
    {
        // Show immediately from cached data, then refresh in the background so the *next* open
        // reflects anything changed in the Hue app.
        var nodes = TrayMenuModel.Build(_settings.IsConnected, _rooms);
        _tray?.ShowFlyout(TrayMenuFlyout.Build(nodes, Invoke), anchorPoint);
        _ = RefreshInBackgroundAsync();
    }

    private async void Invoke(TrayMenuItem item)
    {
        switch (item.Command)
        {
            // TrayMenuModel guarantees the ids these commands need (pinned by
            // TrayMenuModelTests.Room_targeting_commands_always_carry_the_ids_they_need); a null
            // here would mean the model changed without its tests, so drop the click rather than
            // throwing out of an async void handler.
            case TrayCommand.ActivateScene when item.RoomId is not null && item.SceneId is not null:
                await ActivateAsync(item.RoomId, item.SceneId, item.Text);
                break;
            case TrayCommand.TurnRoomOff when item.RoomId is not null:
                await TurnRoomOffAsync(item.RoomId);
                break;
            case TrayCommand.Refresh:
                await RefreshRoomsAsync();
                break;
            case TrayCommand.OpenSettings:
                ShowSettings();
                break;
            case TrayCommand.Exit:
                ExitApp();
                break;
        }
    }

    private async Task ActivateAsync(string roomId, string sceneId, string sceneName)
    {
        var bridge = _settings.ActiveBridge;
        if (bridge is not { IsUsable: true })
            return;
        try
        {
            bool ok = await _hue.ActivateSceneAsync(bridge.BridgeIp, bridge.Username, roomId, sceneId);
            if (!ok)
                Notify($"Couldn't activate \"{sceneName}\".", BalloonKind.Warning);
        }
        catch (Exception ex)
        {
            Notify($"Error activating \"{sceneName}\": {ex.Message}", BalloonKind.Error);
        }
    }

    private async Task TurnRoomOffAsync(string roomId)
    {
        var bridge = _settings.ActiveBridge;
        if (bridge is not { IsUsable: true })
            return;

        string name = _rooms.FirstOrDefault(r => r.Id == roomId)?.Name ?? "room";
        try
        {
            bool ok = await _hue.TurnGroupOffAsync(bridge.BridgeIp, bridge.Username, roomId);
            if (!ok)
                Notify($"Couldn't turn off \"{name}\".", BalloonKind.Warning);
        }
        catch (Exception ex)
        {
            Notify($"Error turning off \"{name}\": {ex.Message}", BalloonKind.Error);
        }
    }

    /// <summary>
    /// Opportunistic refresh (startup, every menu open): skips if one is already running, and fails
    /// silently — the menu still works from cached data, and a balloon on every open while the
    /// bridge is off would just be noise. The explicit "Refresh" menu item reports failures.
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
                Notify($"Failed to load rooms: {ex.Message}", BalloonKind.Error);
        }
    }

    private void ShowSettings(bool exitWhenClosed = false)
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_hue, _settings, _trust);
        _settingsWindow.Closed += async (_, _) =>
        {
            _settingsWindow = null;
            if (exitWhenClosed)
            {
                Exit();
                return;
            }

            // Settings may have changed (new pairing); reload and refresh the menu data.
            _settings = AppSettings.Load();
            BridgeDirectory.SyncTrust(_settings, _trust);
            if (_settings.IsConnected)
                await RefreshRoomsAsync();
        };
        _settingsWindow.Activate();
    }

    private void Notify(string message, BalloonKind kind) =>
        _tray?.ShowBalloon("HueBar", message, kind);

    private void ExitApp()
    {
        _tray?.Dispose();
        _tray = null;
        Exit();
    }
}
