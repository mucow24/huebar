using HueBar.Core;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace HueBar;

/// <summary>
/// Projects the toolkit-free menu shape from <see cref="TrayMenuModel"/> onto real WinUI menu
/// controls. Nothing here styles anything: row heights, hover, corner radius, separators, chevrons,
/// fonts, light/dark and the acrylic backdrop are all the system's, which is the entire point of
/// this layer being three dozen lines instead of a renderer.
/// </summary>
internal static class TrayMenuFlyout
{
    public static MenuFlyout Build(IReadOnlyList<TrayMenuNode> nodes, Action<TrayMenuItem> invoke)
    {
        var flyout = new MenuFlyout
        {
            // WinUI's default entrance transition slides the flyout in vertically. That reads fine
            // on a menu attached to a button in a window; on a tray menu, which the user expects to
            // be *already there* the instant they click, it reads as lag. Win32 tray menus appear
            // immediately, and matching that is the less intrusive behavior.
            //
            // This is the supported switch on the control (FlyoutBase), not a re-templating: every
            // other visual — corners, hover, acrylic, chevrons, fonts — is still the system's.
            // Note it is on/off only; softening the transition instead would mean overriding
            // MenuFlyoutPresenterStyle and hand-authoring the animation, which is precisely the
            // kind of thing this file exists to avoid.
            AreOpenCloseAnimationsEnabled = false,
        };

        foreach (var element in BuildItems(nodes, invoke))
            flyout.Items.Add(element);
        return flyout;
    }

    private static IEnumerable<MenuFlyoutItemBase> BuildItems(
        IReadOnlyList<TrayMenuNode> nodes,
        Action<TrayMenuItem> invoke)
    {
        foreach (var node in nodes)
        {
            switch (node)
            {
                case TrayMenuSeparator:
                    yield return new MenuFlyoutSeparator();
                    break;

                case TrayMenuLabel label:
                    // A statement, not a command ("No rooms found"). Disabled is how a menu says
                    // "this is here to be read, not clicked" — but disabled items are skipped by
                    // menu arrow-key navigation, so the name is set explicitly to give assistive
                    // tech something to announce when it does reach the item.
                    var text = new MenuFlyoutItem { Text = label.Text, IsEnabled = false };
                    AutomationProperties.SetName(text, label.Text);
                    yield return text;
                    break;

                case TrayMenuItem item:
                    var menuItem = new MenuFlyoutItem { Text = item.Text };
                    // A scene's colours, drawn into the same system-owned icon column the area
                    // icons use. Null for everything else, which leaves the column empty rather
                    // than misaligned — WinUI reserves it for the whole flyout either way.
                    menuItem.Icon = SceneSwatchIcon.For(item.Swatch);
                    menuItem.Click += (_, _) => invoke(item);
                    yield return menuItem;
                    break;

                case TrayMenuSubmenu submenu:
                    var sub = new MenuFlyoutSubItem { Text = submenu.Text };
                    // The icon column is the system's: it sits ahead of the text, aligns itself
                    // across the whole flyout and takes the menu's foreground brush, so a room
                    // icon follows light, dark and high contrast without being told to.
                    sub.Icon = AreaIconGeometry.For(submenu.Icon);
                    foreach (var child in BuildItems(submenu.Items, invoke))
                        sub.Items.Add(child);
                    yield return sub;
                    break;

                default:
                    // TrayMenuNode is an open hierarchy: without this a node type added later would
                    // vanish from the menu with no compile error and no runtime signal.
                    throw new NotSupportedException($"Unhandled tray menu node: {node.GetType().Name}");
            }
        }
    }
}
