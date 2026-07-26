using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.Graphics;

namespace HueBar;

/// <summary>
/// The tray icon, and the invisible window it hangs off.
///
/// Two jobs, one window, because both need the same <c>HWND</c>:
/// <list type="bullet">
/// <item><c>Shell_NotifyIcon</c> needs a normal top-level window to send its callbacks to, and to
/// receive the <c>TaskbarCreated</c> broadcast when Explorer restarts. (A message-only window will
/// not do: those do not receive broadcasts, so the icon would vanish for good the first time
/// Explorer crashed.)</item>
/// <item>A XAML flyout needs a <see cref="XamlRoot"/> to anchor to. The window is moved to the
/// point the shell reports for the icon before the flyout opens, and the flyout is allowed out of
/// its bounds, so what the user sees is a menu at the icon rather than anything belonging to a
/// window.</item>
/// </list>
///
/// There is no drawing code here. The menu is a real <see cref="MenuFlyout"/>; this type only
/// decides <em>where</em> the system draws it.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    // WM_APP + 1. Anything in the WM_APP range is ours to define.
    private const uint WM_TRAYCALLBACK = 0x0400 + 1;

    private const uint WM_CONTEXTMENU = 0x007B;
    private const uint NIN_SELECT = 0x0400;      // WM_USER + 0
    private const uint NIN_KEYSELECT = 0x0401;   // WM_USER + 1

    private const uint NIM_ADD = 0x0;
    private const uint NIM_MODIFY = 0x1;
    private const uint NIM_DELETE = 0x2;
    private const uint NIM_SETVERSION = 0x4;

    private const uint NIF_MESSAGE = 0x01;
    private const uint NIF_ICON = 0x02;
    private const uint NIF_TIP = 0x04;
    private const uint NIF_INFO = 0x10;
    private const uint NIF_SHOWTIP = 0x80;

    private const uint NIIF_INFO = 0x1;
    private const uint NIIF_WARNING = 0x2;
    private const uint NIIF_ERROR = 0x3;

    /// <summary>Opts the icon into the modern callback contract. Version 3 and below never deliver
    /// <c>WM_CONTEXTMENU</c> or <c>NIN_SELECT</c>, which is what keyboard access depends on.</summary>
    private const uint NOTIFYICON_VERSION_4 = 4;

    private const uint WM_NULL = 0x0000;
    private const uint WM_QUERYENDSESSION = 0x0011;
    private const uint WM_ENDSESSION = 0x0016;
    private const uint WM_SETTINGCHANGE = 0x001A;
    private const uint WM_DPICHANGED = 0x02E0;

    private const uint DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_DONOTROUND = 1;

    private readonly Window _window;
    private readonly AppWindow _appWindow;
    private readonly Grid _anchor;
    private readonly IntPtr _hwnd;
    private readonly uint _taskbarCreated;
    private readonly SubclassProc _subclass; // rooted: the OS holds a raw pointer to this delegate
    private readonly string _tooltip;
    private readonly EventHandler _processExit;

    private IntPtr _hIcon;
    private FlyoutBase? _openFlyout;
    private bool _iconAdded;
    private bool _disposed;

    /// <summary>Raised when the icon is activated with the left button, Enter or Space.</summary>
    public event Action<PointInt32>? Selected;

    /// <summary>Raised when the icon's context menu is requested — right-click, the Menu key or
    /// Shift+F10. The point is the shell's anchor for the menu, which is correct for keyboard
    /// invocation and on the right monitor; the cursor position is neither.</summary>
    public event Action<PointInt32>? ContextMenuRequested;

    public TrayIcon(string tooltip)
    {
        _tooltip = tooltip;

        _window = new Window();
        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(_window);
        _appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(_hwnd));

        // Strip it to nothing. It is a positioning anchor, not a window the user should ever see.
        if (_appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsAlwaysOnTop = true;
        }
        _appWindow.IsShownInSwitchers = false;

        // Windows clamps a top-level window to SM_CXMINTRACK/SM_CYMINTRACK, so asking AppWindow for
        // 1x1 silently gets you ~198x56 and an opaque rectangle painted at the cursor under the
        // menu. Clipping the window to a 1x1 region is what stops it painting. The window owns the
        // region once set, so it must not be deleted here.
        SetWindowRgn(_hwnd, CreateRectRgn(0, 0, 1, 1), bRedraw: false);

        // The region governs what the window paints; it does not govern its frame. Windows 11
        // rounds every top-level window and strokes the rounded corners from the *window rect*, so
        // the clamped-up anchor traced a button-shaped outline across the taskbar for as long as the
        // menu was open. Opting out of the rounding removes the stroke with it, which is all this
        // window needs — it has no chrome anyone is meant to see. (Windows 10 neither supports the
        // attribute nor rounds windows, so the failed HRESULT there is the right outcome.)
        int corners = DWMWCP_DONOTROUND;
        DwmSetWindowAttribute(_hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corners, sizeof(int));

        _anchor = new Grid();
        _window.Content = _anchor;

        // Activating once realizes the XamlRoot that flyouts need; hide it again immediately.
        _appWindow.MoveAndResize(new RectInt32(0, 0, 1, 1));
        _window.Activate();
        _appWindow.Hide();

        // SetWindowSubclass, not SetWindowLongPtr: WinUI, the presenter and the IME all hook this
        // HWND too, and only the subclass API unwinds safely when they are removed out of order.
        _subclass = HandleMessage;
        SetWindowSubclass(_hwnd, _subclass, UIntPtr.Zero, UIntPtr.Zero);

        _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");

        _hIcon = IconFactory.CreateBulbIcon(TaskbarThemeReader.Current(), GetDpiForWindow(_hwnd));
        AddIcon();

        // NIM_DELETE otherwise runs only from the Exit menu item, leaving a ghost icon behind on
        // logoff or an unhandled exception. The old WinForms shell got this for free when the
        // message loop ended.
        _processExit = (_, _) => RemoveIcon();
        AppDomain.CurrentDomain.ProcessExit += _processExit;
    }

    /// <summary>
    /// Opens <paramref name="flyout"/> at <paramref name="anchorPoint"/> (screen pixels). The
    /// anchor window is moved there first and the flyout is released from its bounds, so the menu
    /// lands where a tray menu belongs regardless of how small the host window is.
    /// </summary>
    public void ShowFlyout(FlyoutBase flyout, PointInt32 anchorPoint)
    {
        if (_disposed)
            return;

        // Detach the previous flyout before hiding it: its Closed can arrive after the new one is
        // already showing, and the stale handler would hide the anchor out from under it.
        if (_openFlyout is { } previous)
        {
            previous.Closed -= OnFlyoutClosed;
            _openFlyout = null;
            previous.Hide();
        }

        _appWindow.Move(anchorPoint);
        _appWindow.Show(activateWindow: true);

        // Without foreground ownership the flyout cannot take keyboard focus and will not
        // light-dismiss when the user clicks away — the long-standing tray-menu quirk. The WM_NULL
        // is the documented other half of the workaround; SetForegroundWindow can be refused, so
        // the post happens either way.
        SetForegroundWindow(_hwnd);
        PostMessageW(_hwnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);

        flyout.ShouldConstrainToRootBounds = false;
        _openFlyout = flyout;
        flyout.Closed += OnFlyoutClosed;

        flyout.ShowAt(_anchor, new FlyoutShowOptions
        {
            // The shell's anchor point sits on the taskbar edge, so the menu opens away from it.
            // WinUI flips the placement automatically when there is no room, which covers a
            // taskbar docked to the top, left or right.
            Placement = FlyoutPlacementMode.Top,
            ShowMode = FlyoutShowMode.Standard,
        });
    }

    private void OnFlyoutClosed(object? sender, object e)
    {
        // Only the flyout we currently consider open may retire the anchor window.
        if (!ReferenceEquals(sender, _openFlyout))
            return;

        _openFlyout!.Closed -= OnFlyoutClosed;
        _openFlyout = null;

        if (!_disposed)
            _appWindow.Hide();
    }

    /// <summary>Shows a balloon / toast from the tray icon.</summary>
    public void ShowBalloon(string title, string message, BalloonKind kind)
    {
        if (_disposed || !_iconAdded)
            return;

        var data = NewData();
        data.uFlags = NIF_INFO;
        data.szInfo = Truncate(message, 255);
        data.szInfoTitle = Truncate(title, 63);
        data.dwInfoFlags = kind switch
        {
            BalloonKind.Error => NIIF_ERROR,
            BalloonKind.Warning => NIIF_WARNING,
            _ => NIIF_INFO,
        };
        Shell_NotifyIconW(NIM_MODIFY, ref data);
    }

    /// <summary>
    /// Registers the icon with the shell. NIM_ADD legitimately fails when the shell is not ready
    /// yet (most commonly when the app is launched at logon), so a failure is retried rather than
    /// swallowed — otherwise the icon silently never appears.
    /// </summary>
    private void AddIcon()
    {
        var data = NewData();
        data.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP;
        data.uCallbackMessage = WM_TRAYCALLBACK;
        data.hIcon = _hIcon;
        data.szTip = Truncate(_tooltip, 127);

        _iconAdded = Shell_NotifyIconW(NIM_ADD, ref data);
        if (!_iconAdded)
        {
            RetryAddAsync();
            return;
        }

        // Must follow NIM_ADD. Without it the icon stays on the version-0 contract and the shell
        // never sends WM_CONTEXTMENU or NIN_SELECT, which is what keyboard access needs.
        var version = NewData();
        version.uVersion = NOTIFYICON_VERSION_4;
        Shell_NotifyIconW(NIM_SETVERSION, ref version);
    }

    private async void RetryAddAsync()
    {
        for (int attempt = 0; attempt < 5 && !_iconAdded && !_disposed; attempt++)
        {
            await Task.Delay(TimeSpan.FromSeconds(1 + attempt));
            if (_disposed)
                return;
            AddIcon();
        }
    }

    private void RemoveIcon()
    {
        if (!_iconAdded)
            return;
        _iconAdded = false;
        var data = NewData();
        Shell_NotifyIconW(NIM_DELETE, ref data);
    }

    /// <summary>
    /// Redraws the icon for the taskbar's current tone and DPI and hands the new bitmap to the
    /// shell. Windows re-themes the app's menu and windows on its own but never touches a
    /// notification-area icon, so this is the app's job: without it the bulb stays white after the
    /// user switches to the light theme, where it is all but invisible.
    /// </summary>
    private void RefreshIcon()
    {
        if (_disposed)
            return;

        var replacement = IconFactory.CreateBulbIcon(TaskbarThemeReader.Current(), GetDpiForWindow(_hwnd));
        if (replacement == IntPtr.Zero)
            return;

        var previous = _hIcon;
        _hIcon = replacement;

        if (_iconAdded)
        {
            var data = NewData();
            data.uFlags = NIF_ICON;
            data.hIcon = _hIcon;
            Shell_NotifyIconW(NIM_MODIFY, ref data);
        }

        // Only after the shell has been handed the replacement.
        if (previous != IntPtr.Zero)
            DestroyIcon(previous);
    }

    private NOTIFYICONDATAW NewData() => new()
    {
        cbSize = Marshal.SizeOf<NOTIFYICONDATAW>(),
        hWnd = _hwnd,
        uID = 1,
        szTip = string.Empty,
        szInfo = string.Empty,
        szInfoTitle = string.Empty,
    };

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];

    /// <summary>
    /// WM_SETTINGCHANGE fires for a great many unrelated preferences; the theme switch is the one
    /// whose lParam names "ImmersiveColorSet".
    /// </summary>
    private static bool IsImmersiveColorSet(IntPtr lParam) =>
        lParam != IntPtr.Zero
        && string.Equals(Marshal.PtrToStringUni(lParam), "ImmersiveColorSet", StringComparison.Ordinal);

    private IntPtr HandleMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data)
    {
        // This runs inside a native window procedure. A managed exception escaping into
        // CallWindowProc's frame is undefined behavior — in practice a silent process kill — so
        // nothing may propagate out of here.
        try
        {
            if (msg == WM_TRAYCALLBACK)
            {
                // Version 4 packs the shell's anchor point into wParam and the event into the low
                // word of lParam. The anchor is correct for keyboard invocation and on the correct
                // monitor; GetCursorPos is neither.
                uint notification = (uint)(lParam.ToInt64() & 0xFFFF);
                var point = new PointInt32(
                    unchecked((short)(wParam.ToInt64() & 0xFFFF)),
                    unchecked((short)((wParam.ToInt64() >> 16) & 0xFFFF)));

                switch (notification)
                {
                    case WM_CONTEXTMENU:
                        ContextMenuRequested?.Invoke(point);
                        return IntPtr.Zero;
                    case NIN_SELECT:
                    case NIN_KEYSELECT:
                        Selected?.Invoke(point);
                        return IntPtr.Zero;
                }
            }
            else if (msg == _taskbarCreated && _taskbarCreated != 0)
            {
                // Explorer restarted and threw away every tray icon; put ours back.
                _iconAdded = false;
                AddIcon();
            }
            else if (msg is WM_QUERYENDSESSION or WM_ENDSESSION)
            {
                // Logging off or shutting down: take the icon with us rather than leaving a ghost.
                RemoveIcon();
            }
            else if (msg == WM_SETTINGCHANGE && IsImmersiveColorSet(lParam))
            {
                // The user flipped the system light/dark preference; the icon has to invert to stay
                // visible against the new taskbar.
                RefreshIcon();
            }
            else if (msg == WM_DPICHANGED)
            {
                // Moved to a display with different scaling: redraw at the new small-icon size
                // rather than letting the shell resample.
                RefreshIcon();
            }
        }
        catch
        {
            // Swallow: there is no safe way to surface this from a window procedure, and letting it
            // cross the native boundary would take the process down.
        }

        return DefSubclassProc(hwnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        AppDomain.CurrentDomain.ProcessExit -= _processExit;

        if (_openFlyout is { } flyout)
        {
            flyout.Closed -= OnFlyoutClosed;
            _openFlyout = null;
            flyout.Hide();
        }

        RemoveIcon();
        RemoveWindowSubclass(_hwnd, _subclass, UIntPtr.Zero);

        if (_hIcon != IntPtr.Zero)
        {
            DestroyIcon(_hIcon);
            _hIcon = IntPtr.Zero;
        }

        _window.Close();
    }

    // ---- Win32 ---------------------------------------------------------------

    private delegate IntPtr SubclassProc(
        IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr refData);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint message, ref NOTIFYICONDATAW data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessageW(string message);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc proc, UIntPtr id, UIntPtr refData);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc proc, UIntPtr id);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hWnd, IntPtr region, bool bRedraw);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, uint attribute, ref int value, int size);
}

internal enum BalloonKind
{
    Info,
    Warning,
    Error,
}
