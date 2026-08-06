using HueBar.Core;

namespace HueBar.Tests;

public class TrayMenuModelTests
{
    /// <summary>A room the bridge did not classify — i.e. a Zone, or a Room with no class.</summary>
    private static Room RoomWith(string id, string name, params (string Id, string Name)[] scenes) =>
        ClassedRoom(id, name, null, scenes);

    private static Room ClassedRoom(
        string id, string name, string? hueClass, params (string Id, string Name)[] scenes)
    {
        var room = new Room { Id = id, Name = name, Class = hueClass };
        foreach (var (sceneId, sceneName) in scenes)
            room.Scenes.Add(new SceneRef { Id = sceneId, Name = sceneName });
        return room;
    }

    private static List<Room> SampleRooms() => new()
    {
        ClassedRoom("1", "Living Room", "Living room", ("sA", "Bright"), ("sB", "Relax")),
        ClassedRoom("2", "Kitchen", "Kitchen", ("sC", "Cooking")),
    };

    private static IEnumerable<string> LabelsOf(IEnumerable<TrayMenuNode> nodes) =>
        nodes.Select(n => n switch
        {
            TrayMenuItem i => i.Text,
            TrayMenuLabel l => l.Text,
            TrayMenuSubmenu s => s.Text,
            TrayMenuSeparator => "---",
            _ => "?",
        });

    // ---- Icons ----------------------------------------------------------------

    [Fact]
    public void Room_submenus_carry_the_icon_for_their_class()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleRooms());

        var submenus = nodes.OfType<TrayMenuSubmenu>().ToDictionary(s => s.Text, s => s.Icon);
        Assert.Equal(RoomIcon.Chair, submenus["Living Room"]);
        Assert.Equal(RoomIcon.Skillet, submenus["Kitchen"]);
    }

    [Fact]
    public void An_unclassified_room_falls_back_to_the_light_group()
    {
        // Named "Attic", which is a Hue class — but the bridge did not say so, and the name is not
        // consulted. Every zone lands here too, so the icon column stays filled all the way down.
        var rooms = new List<Room> { RoomWith("9", "Attic") };

        var nodes = TrayMenuModel.Build(isConnected: true, rooms);

        Assert.Equal(RoomIcon.LightGroup, Assert.Single(nodes.OfType<TrayMenuSubmenu>()).Icon);
    }

    // ---- Disconnected ---------------------------------------------------------

    [Fact]
    public void Disconnected_menu_offers_a_way_to_connect()
    {
        var nodes = TrayMenuModel.Build(isConnected: false, Array.Empty<Room>());

        Assert.Contains(nodes.OfType<TrayMenuItem>(),
            i => i.Command == TrayCommand.OpenSettings);
    }

    [Fact]
    public void Disconnected_menu_says_so()
    {
        var nodes = TrayMenuModel.Build(isConnected: false, Array.Empty<Room>());

        Assert.Contains(nodes.OfType<TrayMenuLabel>(), l => l.Text == "Not connected to a bridge");
    }

    [Fact]
    public void Disconnected_menu_offers_no_refresh()
    {
        // Nothing to refresh without a bridge; offering it would just produce an error balloon.
        var nodes = TrayMenuModel.Build(isConnected: false, Array.Empty<Room>());

        Assert.DoesNotContain(nodes.OfType<TrayMenuItem>(), i => i.Command == TrayCommand.Refresh);
    }

    [Fact]
    public void Disconnected_menu_ignores_any_stale_cached_rooms()
    {
        // Rooms can still be in memory from a previous session after the bridge is forgotten.
        var nodes = TrayMenuModel.Build(isConnected: false, SampleRooms());

        Assert.Empty(nodes.OfType<TrayMenuSubmenu>());
    }

    // ---- Connected, no rooms --------------------------------------------------

    [Fact]
    public void Connected_with_no_rooms_says_so_and_offers_refresh()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, Array.Empty<Room>());

        Assert.Contains(nodes.OfType<TrayMenuLabel>(), l => l.Text == "No rooms found");
        Assert.Contains(nodes.OfType<TrayMenuItem>(), i => i.Command == TrayCommand.Refresh);
        Assert.Contains(nodes.OfType<TrayMenuItem>(), i => i.Command == TrayCommand.OpenSettings);
    }

    // ---- Connected, with rooms ------------------------------------------------

    [Fact]
    public void Each_room_becomes_a_submenu_in_the_order_given()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleRooms());

        Assert.Equal(new[] { "Living Room", "Kitchen" },
            nodes.OfType<TrayMenuSubmenu>().Select(s => s.Text));
    }

    [Fact]
    public void A_rooms_scenes_are_listed_in_the_order_given()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleRooms());

        var living = nodes.OfType<TrayMenuSubmenu>().Single(s => s.Text == "Living Room");
        Assert.Equal(new[] { "Bright", "Relax" },
            living.Items.OfType<TrayMenuItem>()
                  .Where(i => i.Command == TrayCommand.ActivateScene)
                  .Select(i => i.Text));
    }

    [Fact]
    public void A_scene_item_carries_both_its_room_and_scene_id()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleRooms());

        var living = nodes.OfType<TrayMenuSubmenu>().Single(s => s.Text == "Living Room");
        var bright = living.Items.OfType<TrayMenuItem>().Single(i => i.Text == "Bright");

        Assert.Equal(TrayCommand.ActivateScene, bright.Command);
        Assert.Equal("1", bright.RoomId);
        Assert.Equal("sA", bright.SceneId);
    }

    [Fact]
    public void Every_room_submenu_ends_with_all_off_targeting_that_room()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleRooms());

        foreach (var submenu in nodes.OfType<TrayMenuSubmenu>())
        {
            var last = Assert.IsType<TrayMenuItem>(submenu.Items[^1]);
            Assert.Equal("All off", last.Text);
            Assert.Equal(TrayCommand.TurnRoomOff, last.Command);
            Assert.Null(last.SceneId);
        }

        var kitchen = nodes.OfType<TrayMenuSubmenu>().Single(s => s.Text == "Kitchen");
        Assert.Equal("2", ((TrayMenuItem)kitchen.Items[^1]).RoomId);
    }

    [Fact]
    public void A_room_with_no_scenes_says_so_but_can_still_be_turned_off()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, new[] { RoomWith("7", "Garage") });

        var garage = nodes.OfType<TrayMenuSubmenu>().Single();
        Assert.Contains(garage.Items.OfType<TrayMenuLabel>(), l => l.Text == "No scenes");
        Assert.Contains(garage.Items.OfType<TrayMenuItem>(), i => i.Command == TrayCommand.TurnRoomOff);
    }

    // ---- Invariants across every branch ---------------------------------------

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(true, 2)]
    public void Exit_is_always_the_last_entry(bool connected, int roomCount)
    {
        var rooms = roomCount == 0 ? new List<Room>() : SampleRooms();

        var nodes = TrayMenuModel.Build(connected, rooms);

        var last = Assert.IsType<TrayMenuItem>(nodes[^1]);
        Assert.Equal(TrayCommand.Exit, last.Command);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(true, 2)]
    public void Settings_is_always_reachable(bool connected, int roomCount)
    {
        var rooms = roomCount == 0 ? new List<Room>() : SampleRooms();

        var nodes = TrayMenuModel.Build(connected, rooms);

        Assert.Contains(nodes.OfType<TrayMenuItem>(), i => i.Command == TrayCommand.OpenSettings);
    }

    [Fact]
    public void Menu_never_starts_or_ends_with_a_separator()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleRooms());

        Assert.IsNotType<TrayMenuSeparator>(nodes[0]);
        Assert.IsNotType<TrayMenuSeparator>(nodes[^1]);
    }

    [Fact]
    public void Menu_never_has_two_separators_in_a_row()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleRooms());

        foreach (var (a, b) in nodes.Zip(nodes.Skip(1)))
            Assert.False(a is TrayMenuSeparator && b is TrayMenuSeparator);
    }

    [Fact]
    public void Room_targeting_commands_always_carry_the_ids_they_need()
    {
        // App.Invoke dispatches on these ids. This is the invariant that lets it treat a missing
        // id as "impossible" rather than dereferencing null inside an async void handler.
        var nodes = TrayMenuModel.Build(isConnected: true, SampleRooms());

        var targeted = nodes.OfType<TrayMenuSubmenu>()
            .SelectMany(s => s.Items)
            .OfType<TrayMenuItem>()
            .ToList();

        Assert.NotEmpty(targeted);
        foreach (var item in targeted)
        {
            switch (item.Command)
            {
                case TrayCommand.ActivateScene:
                    Assert.False(string.IsNullOrEmpty(item.RoomId));
                    Assert.False(string.IsNullOrEmpty(item.SceneId));
                    break;
                case TrayCommand.TurnRoomOff:
                    Assert.False(string.IsNullOrEmpty(item.RoomId));
                    break;
            }
        }
    }

    [Fact]
    public void App_level_commands_carry_no_room_or_scene_id()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleRooms());

        foreach (var item in nodes.OfType<TrayMenuItem>())
        {
            Assert.Null(item.RoomId);
            Assert.Null(item.SceneId);
        }
    }

    // ---- Labels are verbatim --------------------------------------------------

    [Fact]
    public void Ampersands_in_bridge_names_are_not_escaped()
    {
        // Win32/WinForms menus need "&&" to render one "&"; XAML menus do not, and doubling it
        // there shows the user a literal second ampersand. This is the regression that the old
        // MenuText.Escape would reintroduce.
        var rooms = new[] { RoomWith("1", "Mum & Dad's", ("s1", "Wake & Read")) };

        var nodes = TrayMenuModel.Build(isConnected: true, rooms);

        var room = nodes.OfType<TrayMenuSubmenu>().Single();
        Assert.Equal("Mum & Dad's", room.Text);
        Assert.Contains(room.Items.OfType<TrayMenuItem>(), i => i.Text == "Wake & Read");
    }

    [Fact]
    public void The_apps_own_ampersand_label_is_verbatim_too()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleRooms());

        Assert.Contains("Refresh rooms & scenes", LabelsOf(nodes));
    }
}
