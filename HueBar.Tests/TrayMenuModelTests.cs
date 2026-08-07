using HueBar.Core;

namespace HueBar.Tests;

public class TrayMenuModelTests
{
    private static Area AreaWith(
        string id,
        string name,
        string? archetype = null,
        string? groupedLightId = "gl-1",
        params (string Id, string Name)[] scenes)
    {
        var area = new Area
        {
            Id = id,
            Name = name,
            Kind = AreaKind.Room,
            Archetype = archetype,
            GroupedLightId = groupedLightId,
        };
        foreach (var (sceneId, sceneName) in scenes)
            area.Scenes.Add(new SceneRef { Id = sceneId, Name = sceneName });
        return area;
    }

    private static readonly SwatchColor[] SampleSwatch =
        [new(255, 0, 0), new(0, 255, 0)];

    private static List<Area> SampleAreas() => new()
    {
        AreaWith("1", "Living Room", "living_room", "gl-living", ("sA", "Bright"), ("sB", "Relax")),
        AreaWith("2", "Kitchen", "kitchen", "gl-kitchen", ("sC", "Cooking")),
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
    public void Area_submenus_carry_the_icon_for_their_archetype()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleAreas());

        var submenus = nodes.OfType<TrayMenuSubmenu>().ToDictionary(s => s.Text, s => s.Icon);
        Assert.Equal(AreaIcon.Chair, submenus["Living Room"]);
        Assert.Equal(AreaIcon.Skillet, submenus["Kitchen"]);
    }

    [Fact]
    public void An_area_with_no_archetype_falls_back_to_the_light_group()
    {
        // Named "Attic", which is a real archetype — but the bridge did not say so, and the name is
        // not consulted. The icon column stays filled all the way down.
        var areas = new List<Area> { AreaWith("9", "Attic") };

        var nodes = TrayMenuModel.Build(isConnected: true, areas);

        Assert.Equal(AreaIcon.LightGroup, Assert.Single(nodes.OfType<TrayMenuSubmenu>()).Icon);
    }

    [Fact]
    public void A_zone_carries_the_icon_for_its_own_archetype()
    {
        // Under v1 every zone landed on the fallback icon because zones had no classification.
        var zone = new Area
        {
            Id = "z1",
            Name = "Downstairs",
            Kind = AreaKind.Zone,
            Archetype = "downstairs",
            GroupedLightId = "gl-z1",
        };

        var nodes = TrayMenuModel.Build(isConnected: true, new List<Area> { zone });

        Assert.Equal(AreaIcon.South, Assert.Single(nodes.OfType<TrayMenuSubmenu>()).Icon);
    }

    // ---- Disconnected ---------------------------------------------------------

    [Fact]
    public void Disconnected_menu_offers_a_way_to_connect()
    {
        var nodes = TrayMenuModel.Build(isConnected: false, Array.Empty<Area>());

        Assert.Contains(nodes.OfType<TrayMenuItem>(),
            i => i.Command == TrayCommand.OpenSettings);
    }

    [Fact]
    public void Disconnected_menu_says_so()
    {
        var nodes = TrayMenuModel.Build(isConnected: false, Array.Empty<Area>());

        Assert.Contains(nodes.OfType<TrayMenuLabel>(), l => l.Text == "Not connected to a bridge");
    }

    [Fact]
    public void Disconnected_menu_offers_no_refresh()
    {
        // Nothing to refresh without a bridge; offering it would just produce an error balloon.
        var nodes = TrayMenuModel.Build(isConnected: false, Array.Empty<Area>());

        Assert.DoesNotContain(nodes.OfType<TrayMenuItem>(), i => i.Command == TrayCommand.Refresh);
    }

    [Fact]
    public void Disconnected_menu_ignores_any_stale_cached_areas()
    {
        // Areas can still be in memory from a previous session after the bridge is forgotten.
        var nodes = TrayMenuModel.Build(isConnected: false, SampleAreas());

        Assert.Empty(nodes.OfType<TrayMenuSubmenu>());
    }

    // ---- Connected, no areas --------------------------------------------------

    [Fact]
    public void Connected_with_no_areas_says_so_and_offers_refresh()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, Array.Empty<Area>());

        Assert.Contains(nodes.OfType<TrayMenuLabel>(), l => l.Text == "No rooms found");
        Assert.Contains(nodes.OfType<TrayMenuItem>(), i => i.Command == TrayCommand.Refresh);
        Assert.Contains(nodes.OfType<TrayMenuItem>(), i => i.Command == TrayCommand.OpenSettings);
    }

    // ---- Connected, with areas ------------------------------------------------

    [Fact]
    public void Each_area_becomes_a_submenu_in_the_order_given()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleAreas());

        Assert.Equal(new[] { "Living Room", "Kitchen" },
            nodes.OfType<TrayMenuSubmenu>().Select(s => s.Text));
    }

    [Fact]
    public void An_areas_scenes_are_listed_in_the_order_given()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleAreas());

        var living = nodes.OfType<TrayMenuSubmenu>().Single(s => s.Text == "Living Room");
        Assert.Equal(new[] { "Bright", "Relax" },
            living.Items.OfType<TrayMenuItem>()
                  .Where(i => i.Command == TrayCommand.ActivateScene)
                  .Select(i => i.Text));
    }

    [Fact]
    public void A_scene_item_carries_its_scene_id_and_nothing_else()
    {
        // v2 recalls the scene resource itself — it already knows which area it belongs to — so an
        // area id on a scene item would be dead weight the dispatcher would have to ignore.
        var nodes = TrayMenuModel.Build(isConnected: true, SampleAreas());

        var living = nodes.OfType<TrayMenuSubmenu>().Single(s => s.Text == "Living Room");
        var bright = living.Items.OfType<TrayMenuItem>().Single(i => i.Text == "Bright");

        Assert.Equal(TrayCommand.ActivateScene, bright.Command);
        Assert.Equal("sA", bright.SceneId);
        Assert.Null(bright.GroupedLightId);
    }

    [Fact]
    public void Every_area_submenu_ends_with_all_off_targeting_its_grouped_light()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleAreas());

        foreach (var submenu in nodes.OfType<TrayMenuSubmenu>())
        {
            var last = Assert.IsType<TrayMenuItem>(submenu.Items[^1]);
            Assert.Equal("All off", last.Text);
            Assert.Equal(TrayCommand.TurnAreaOff, last.Command);
            Assert.Null(last.SceneId);
        }

        var kitchen = nodes.OfType<TrayMenuSubmenu>().Single(s => s.Text == "Kitchen");
        Assert.Equal("gl-kitchen", ((TrayMenuItem)kitchen.Items[^1]).GroupedLightId);
    }

    [Fact]
    public void All_off_is_omitted_when_an_area_has_no_grouped_light()
    {
        // Nothing to address the command to. Offering a control that cannot be sent anywhere would
        // fail at click time with an error the user can do nothing about.
        var areas = new List<Area> { AreaWith("7", "Garage", groupedLightId: null, scenes: ("s1", "Bright")) };

        var nodes = TrayMenuModel.Build(isConnected: true, areas);

        var garage = Assert.Single(nodes.OfType<TrayMenuSubmenu>());
        Assert.DoesNotContain(garage.Items.OfType<TrayMenuItem>(), i => i.Command == TrayCommand.TurnAreaOff);
        Assert.DoesNotContain(garage.Items, n => n is TrayMenuSeparator);
        Assert.Contains(garage.Items.OfType<TrayMenuItem>(), i => i.Text == "Bright");
    }

    [Fact]
    public void An_area_with_no_scenes_says_so_but_can_still_be_turned_off()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, new[] { AreaWith("7", "Garage") });

        var garage = nodes.OfType<TrayMenuSubmenu>().Single();
        Assert.Contains(garage.Items.OfType<TrayMenuLabel>(), l => l.Text == "No scenes");
        Assert.Contains(garage.Items.OfType<TrayMenuItem>(), i => i.Command == TrayCommand.TurnAreaOff);
    }

    [Fact]
    public void A_scene_item_carries_its_swatch_to_the_ui_layer()
    {
        // Core does the colour maths; the UI only paints. That split only holds if the colours
        // actually travel with the menu node.
        var area = AreaWith("1", "Lounge", "living_room");
        area.Scenes.Add(new SceneRef { Id = "sA", Name = "Bright", Swatch = SampleSwatch });

        var nodes = TrayMenuModel.Build(isConnected: true, new List<Area> { area });

        var bright = nodes.OfType<TrayMenuSubmenu>().Single()
            .Items.OfType<TrayMenuItem>().Single(i => i.Text == "Bright");
        Assert.Equal(SampleSwatch, bright.Swatch);
    }

    [Fact]
    public void Non_scene_items_carry_no_swatch()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleAreas());

        var everyItem = nodes.OfType<TrayMenuItem>()
            .Concat(nodes.OfType<TrayMenuSubmenu>().SelectMany(s => s.Items).OfType<TrayMenuItem>())
            .Where(i => i.Command != TrayCommand.ActivateScene);

        Assert.All(everyItem, i => Assert.Null(i.Swatch));
    }

    // ---- Invariants across every branch ---------------------------------------

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(true, 2)]
    public void Exit_is_always_the_last_entry(bool connected, int areaCount)
    {
        var areas = areaCount == 0 ? new List<Area>() : SampleAreas();

        var nodes = TrayMenuModel.Build(connected, areas);

        var last = Assert.IsType<TrayMenuItem>(nodes[^1]);
        Assert.Equal(TrayCommand.Exit, last.Command);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(true, 2)]
    public void Settings_is_always_reachable(bool connected, int areaCount)
    {
        var areas = areaCount == 0 ? new List<Area>() : SampleAreas();

        var nodes = TrayMenuModel.Build(connected, areas);

        Assert.Contains(nodes.OfType<TrayMenuItem>(), i => i.Command == TrayCommand.OpenSettings);
    }

    [Fact]
    public void Menu_never_starts_or_ends_with_a_separator()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleAreas());

        Assert.IsNotType<TrayMenuSeparator>(nodes[0]);
        Assert.IsNotType<TrayMenuSeparator>(nodes[^1]);
    }

    [Fact]
    public void Menu_never_has_two_separators_in_a_row()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleAreas());

        foreach (var (a, b) in nodes.Zip(nodes.Skip(1)))
            Assert.False(a is TrayMenuSeparator && b is TrayMenuSeparator);
    }

    [Fact]
    public void Targeted_commands_always_carry_the_id_they_need()
    {
        // App.Invoke dispatches on these ids. This is the invariant that lets it treat a missing
        // id as "impossible" rather than dereferencing null inside an async void handler.
        var nodes = TrayMenuModel.Build(isConnected: true, SampleAreas());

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
                    Assert.False(string.IsNullOrEmpty(item.SceneId));
                    break;
                case TrayCommand.TurnAreaOff:
                    Assert.False(string.IsNullOrEmpty(item.GroupedLightId));
                    break;
            }
        }
    }

    [Fact]
    public void App_level_commands_carry_no_target_id()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleAreas());

        foreach (var item in nodes.OfType<TrayMenuItem>())
        {
            Assert.Null(item.SceneId);
            Assert.Null(item.GroupedLightId);
        }
    }

    // ---- Labels are verbatim --------------------------------------------------

    [Fact]
    public void Ampersands_in_area_names_are_not_escaped()
    {
        // Win32/WinForms menus need "&&" to render one "&"; XAML menus do not, and doubling it
        // there shows the user a literal second ampersand. This is the regression that the old
        // MenuText.Escape would reintroduce.
        var areas = new[] { AreaWith("1", "Mum & Dad's", scenes: ("s1", "Wake & Read")) };

        var nodes = TrayMenuModel.Build(isConnected: true, areas);

        var area = nodes.OfType<TrayMenuSubmenu>().Single();
        Assert.Equal("Mum & Dad's", area.Text);
        Assert.Contains(area.Items.OfType<TrayMenuItem>(), i => i.Text == "Wake & Read");
    }

    [Fact]
    public void The_apps_own_ampersand_label_is_verbatim_too()
    {
        var nodes = TrayMenuModel.Build(isConnected: true, SampleAreas());

        Assert.Contains("Refresh rooms & scenes", LabelsOf(nodes));
    }
}
