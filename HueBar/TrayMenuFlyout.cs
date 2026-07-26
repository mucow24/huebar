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
        var flyout = new MenuFlyout();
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
                    menuItem.Click += (_, _) => invoke(item);
                    yield return menuItem;
                    break;

                case TrayMenuSubmenu submenu:
                    var sub = new MenuFlyoutSubItem { Text = submenu.Text };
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
