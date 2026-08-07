using System.Runtime.InteropServices;
using HueBar.Core;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.System;

namespace HueBar;

/// <summary>
/// The settings window. Lists the bridges HueBar has paired with and lets you switch the active one
/// (instant — no link-button press, because the app key is already stored), add another bridge
/// (discover or type its IP, then pair once), forget one, and toggle whether zones appear in the
/// tray menu. On any change the shared <see cref="AppSettings"/> is saved to disk; the tray reloads
/// it when this window closes.
///
/// There is no theming code: WinUI controls follow the system's light/dark preference, accent color
/// and high-contrast settings on their own.
/// </summary>
public sealed partial class SettingsWindow : Window
{
    /// <summary>Initial window size, in device-independent pixels.</summary>
    private const int WidthDips = 540;
    private const int HeightDips = 640;

    /// <summary>The validating transport. Discovery and pairing run before any application key
    /// exists, so this pane binds clients as it needs them rather than holding a credentialed
    /// one.</summary>
    private readonly HttpClient _http;
    private readonly AppSettings _settings;

    /// <summary>Shared with the app so a bridge paired here is trusted by the tray's client too,
    /// without either having to reload the other's state.</summary>
    private readonly BridgeTrustRegistry _trust;

    private CancellationTokenSource? _cts;

    public SettingsWindow(HttpClient http, AppSettings settings, BridgeTrustRegistry trust)
    {
        _http = http;
        _settings = settings;
        _trust = trust;

        InitializeComponent();

        Title = "HueBar — Settings";
        // Mica is the Windows 11 material for app windows; the OS draws it, including its dark
        // variant and its fallback on machines where it is unavailable.
        SystemBackdrop = new MicaBackdrop();

        SizeAndCenter();

        _includeZones.IsChecked = _settings.IncludeZones;
        RenderBridges();

        if (_settings.IsConnected)
            SetStatus($"Controlling {_settings.ActiveBridge!.DisplayName}. Switch bridges above, or add another below.");

        Closed += (_, _) => CancelPending();
    }

    private void SizeAndCenter()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var id = Win32Interop.GetWindowIdFromWindow(hwnd);
        var appWindow = AppWindow.GetFromWindowId(id);

        if (appWindow.Presenter is OverlappedPresenter presenter)
            presenter.IsMaximizable = false;

        // AppWindow works in physical pixels; the sizes above are DIPs.
        double scale = GetDpiForWindow(hwnd) / 96.0;
        int width = (int)Math.Round(WidthDips * scale);
        int height = (int)Math.Round(HeightDips * scale);

        var work = DisplayArea.GetFromWindowId(id, DisplayAreaFallback.Primary).WorkArea;
        appWindow.MoveAndResize(new RectInt32(
            work.X + (work.Width - width) / 2,
            work.Y + (work.Height - height) / 2,
            width,
            height));
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    // ---- Bridge list ----------------------------------------------------------

    private void RenderBridges()
    {
        _bridgeList.Children.Clear();

        _emptyBridges.Visibility = _settings.Bridges.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var bridge in _settings.Bridges)
            _bridgeList.Children.Add(BuildBridgeRow(bridge));
    }

    private UIElement BuildBridgeRow(BridgeEntry bridge)
    {
        bool isActive = bridge.Id == _settings.ActiveBridgeId;

        var text = new StackPanel();
        text.Children.Add(new TextBlock
        {
            Text = bridge.DisplayName,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        // Show the IP on its own line only when the primary label is a *name* (else it would repeat).
        if (!string.Equals(bridge.DisplayName, bridge.BridgeIp, StringComparison.Ordinal))
        {
            // Styled, not assigned a resolved Brush: a Brush instance pulled out of the dictionary
            // is a snapshot and would keep the old theme's color if the system flipped light/dark
            // while this window is open. The Setter in BridgeIpText uses ThemeResource, which
            // re-resolves.
            text.Children.Add(new TextBlock
            {
                Text = bridge.BridgeIp,
                Style = (Style)_root.Resources["BridgeIpText"],
            });
        }

        var radio = new RadioButton
        {
            GroupName = "bridges",
            Content = text,
            IsChecked = isActive,
            Tag = bridge.Id,
            VerticalAlignment = VerticalAlignment.Center,
        };
        // Attached AFTER IsChecked is set above, so re-rendering never re-fires this as a "switch".
        radio.Checked += OnBridgeChecked;
        Grid.SetColumn(radio, 0);

        var forget = new HyperlinkButton
        {
            Content = "Forget",
            Tag = bridge.Id,
            VerticalAlignment = VerticalAlignment.Center,
        };
        forget.Click += OnForget;
        Grid.SetColumn(forget, 1);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(radio);
        grid.Children.Add(forget);

        return new Grid { Children = { grid }, Padding = new Thickness(4, 2, 4, 2) };
    }

    private void OnBridgeChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string id } && id != _settings.ActiveBridgeId)
        {
            _settings.SetActiveBridge(id);
            _settings.Save();
            SetStatus($"Switched to {_settings.ActiveBridge?.DisplayName}.");
        }
    }

    private void OnForget(object sender, RoutedEventArgs e)
    {
        if (sender is HyperlinkButton { Tag: string id })
        {
            BridgeDirectory.Forget(_settings, _trust, id);
            _settings.Save();
            RenderBridges();
            SetStatus(_settings.Bridges.Count == 0
                ? "All bridges removed. Add one below to reconnect."
                : $"Bridge forgotten. Now controlling {_settings.ActiveBridge?.DisplayName}.");
        }
    }

    private void OnIncludeZonesChanged(object sender, RoutedEventArgs e)
    {
        _settings.IncludeZones = _includeZones.IsChecked == true;
        _settings.Save();
    }

    // ---- Add a bridge (discover + pair) --------------------------------------

    private void OnIpBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        // WinUI has no IsDefault on Button; Enter in the IP box is the natural equivalent.
        if (e.Key == VirtualKey.Enter && _connectButton.IsEnabled)
        {
            e.Handled = true;
            OnConnect(_connectButton, new RoutedEventArgs());
        }
    }

    private async void OnDiscover(object sender, RoutedEventArgs e)
    {
        _discoverButton.IsEnabled = false;
        SetStatus("Searching for bridges on your network…");
        try
        {
            var bridges = await HueClient.Unauthenticated(_http).DiscoverBridgesAsync();
            if (bridges.Count == 0)
            {
                SetStatus("No bridges found automatically. Enter the bridge's IP address manually.");
            }
            else
            {
                _ipBox.Text = bridges[0].InternalIpAddress ?? "";
                SetStatus(bridges.Count == 1
                    ? $"Found a bridge at {_ipBox.Text}."
                    : $"Found {bridges.Count} bridges; using {_ipBox.Text}. Edit the IP if this is the wrong one.");
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Discovery failed: {ex.Message}");
        }
        finally
        {
            _discoverButton.IsEnabled = true;
        }
    }

    private async void OnConnect(object sender, RoutedEventArgs e)
    {
        var ip = _ipBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(ip))
        {
            SetStatus("Enter or discover a bridge IP address first.");
            return;
        }

        _connectButton.IsEnabled = false;
        _discoverButton.IsEnabled = false;
        _cts = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        SetStatus("Press the link button on top of your Hue bridge now… waiting up to 30 seconds.");

        try
        {
            // The whole sequence — open first contact, run the link-button loop, reconcile the
            // certificate against /config, save, pin, close first contact — lives in
            // HueBar.Core.BridgeOnboarding so it is executed by tests rather than reproduced by
            // them. All that is left here is turning the report into a sentence.
            var report = await BridgeOnboarding.RunAsync(
                _settings,
                _trust,
                ip,
                ct => HueClient.Unauthenticated(_http).PairAsync(ip, ct: ct),
                async (applicationKey, ct) =>
                {
                    // The key exists only from this point, so the client that asks the bridge who
                    // it is has to be built here rather than passed in.
                    var hue = new HueClient(_http, ip, applicationKey);
                    return new BridgeDescription(
                        await hue.GetBridgeIdAsync(ct),
                        await hue.GetBridgeNameAsync(ct));
                },
                ct => Task.Delay(1500, ct),
                _cts.Token);

            switch (report.Result)
            {
                case BridgeOnboardingResult.Connected:
                    _settings.Save();
                    _ipBox.Text = "";
                    RenderBridges();
                    SetStatus($"Connected to {_settings.ActiveBridge!.DisplayName}. Add another bridge, or close this window.");
                    break;

                case BridgeOnboardingResult.IdentityMismatch:
                    SetStatus(
                        $"Refused: the certificate at {ip} identifies bridge {report.PresentedId}, "
                        + $"but the bridge reports {report.ReportedId}. Not adding it.");
                    break;

                case BridgeOnboardingResult.BridgeError:
                    SetStatus($"Bridge error: {report.ErrorMessage}");
                    break;

                case BridgeOnboardingResult.TimedOut:
                    SetStatus("Timed out waiting for the link button. Press it, then click Connect again.");
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            // Not the pairing deadline (BridgePairing folds that into TimedOut) — this is the HTTP
            // request itself giving up because nothing answered at that address.
            SetStatus("The bridge did not respond. Check the IP address and that the bridge is reachable.");
        }
        catch (Exception ex)
        {
            // A refused certificate arrives here as a generic transport failure. If the validator
            // refused it, say what it actually objected to rather than blaming the network.
            SetStatus(
                BridgeHttp.DescribeLastRejection(_trust, ip)
                ?? $"Connection failed: {ex.Message}. Check the IP address and that the bridge is reachable.");
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            _connectButton.IsEnabled = true;
            _discoverButton.IsEnabled = true;
        }
    }

    private void SetStatus(string text) => _statusLabel.Text = text;

    /// <summary>Cancels any in-flight pairing wait.</summary>
    private void CancelPending()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }
}
