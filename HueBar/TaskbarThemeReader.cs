using HueBar.Core;
using Microsoft.Win32;

namespace HueBar;

/// <summary>
/// Reads the current Windows taskbar theme preference from the registry. This is the platform glue
/// that can't run headlessly; the interpretation of the value lives in (and is tested via)
/// <see cref="TaskbarTheme.FromRegistryValue"/> in HueBar.Core.
/// </summary>
internal static class TaskbarThemeReader
{
    private const string PersonalizeKey =
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>
    /// What the taskbar looks like right now, defaulting to <see cref="TaskbarTone.Dark"/> if the
    /// preference can't be read for any reason.
    /// </summary>
    public static TaskbarTone Current()
    {
        try
        {
            // Null default => absent value is reported as "no value", which Core maps to Dark.
            var raw = Registry.GetValue(PersonalizeKey, "SystemUsesLightTheme", null);
            return TaskbarTheme.FromRegistryValue(raw);
        }
        catch
        {
            return TaskbarTone.Dark;
        }
    }
}
