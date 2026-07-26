namespace HueBar.Core;

/// <summary>Which way a tray icon must be drawn to stay legible against the taskbar.</summary>
public enum TaskbarTone
{
    /// <summary>Light taskbar — the icon must be dark.</summary>
    Light,

    /// <summary>Dark taskbar — the icon must be light.</summary>
    Dark,
}

/// <summary>
/// Interprets the operating system's <em>taskbar</em> theme preference.
///
/// This is deliberately not the same thing as the app theme. WinUI themes the menu and the
/// settings window from the app preference on its own, and HueBar has no say in it. Nothing,
/// however, themes an application's notification-area icon: that is a bitmap the app hands to the
/// shell, so the app has to draw it in the right polarity itself or it disappears against a
/// taskbar of the same shade.
///
/// Windows records the taskbar preference under
/// <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\SystemUsesLightTheme</c>
/// as a DWORD: <c>1</c> = light taskbar, <c>0</c> = dark, absent = dark (the OS default, and the
/// safer assumption — a white bulb on a dark taskbar is the common case).
///
/// The registry <em>read</em> is platform glue and lives in the UI layer; this mapping is the part
/// with a contract worth pinning, so it lives here and is unit-tested headlessly.
/// </summary>
public static class TaskbarTheme
{
    /// <summary>
    /// Maps a raw <c>SystemUsesLightTheme</c> registry value (as returned boxed by
    /// <c>Registry.GetValue</c>) to the tone the icon must be drawn for. Only an explicit
    /// <c>1</c> means a light taskbar; anything else — <c>0</c>, a missing value
    /// (<see langword="null"/>), or an unexpected type — falls back to
    /// <see cref="TaskbarTone.Dark"/>.
    /// </summary>
    public static TaskbarTone FromRegistryValue(object? systemUsesLightTheme) =>
        systemUsesLightTheme is int value && value == 1 ? TaskbarTone.Light : TaskbarTone.Dark;
}

/// <summary>
/// The two colors the tray icon is drawn in, per taskbar tone.
///
/// This is not a re-introduction of the hand-authored system palettes this project used to carry:
/// WinUI supplies every color for the menu and the settings window, and none of these are used
/// there. An application's own icon artwork is the one thing the OS cannot color for you, and
/// choosing its polarity is a real branch — the one that used to be missing, which left a white
/// bulb invisible on a light taskbar — so it lives here where it can be tested.
/// </summary>
public static class TrayIconPalette
{
    /// <summary>The bulb's fill. Must contrast with the taskbar behind it.</summary>
    public static string Body(TaskbarTone tone) =>
        tone == TaskbarTone.Light ? "#202020" : "#FFFFFF";

    /// <summary>The hairline around the bulb, for definition against a similar-toned background.</summary>
    public static string Edge(TaskbarTone tone) =>
        tone == TaskbarTone.Light ? "#EBEBEB" : "#464646";
}
