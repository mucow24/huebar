using HueBar.Core;

namespace HueBar.Tests;

/// <summary>
/// Turning the bridge's rooms, zones and scenes into the areas the tray menu is built from.
///
/// <para>Several tests the v1 mapper needed have no successor here, and their absence is the
/// point: v1 returned every kind of group from one endpoint keyed by id, so it had to filter on
/// <c>type</c> strings and match <c>GroupScene</c> case-insensitively. v2 serves rooms and zones
/// from separate endpoints and every scene names its area directly, so there is nothing left to
/// filter and no string comparison that could go wrong.</para>
/// </summary>
public class AreaMapperTests
{
    private const string LoungeId = "11111111-1111-1111-1111-111111111111";
    private const string HallwayId = "22222222-2222-2222-2222-222222222222";
    private const string ZoneId = "33333333-3333-3333-3333-333333333333";

    private static HueArea AreaResource(
        string id,
        string name,
        string? archetype = "other",
        string? groupedLightId = "gl-1") =>
        new()
        {
            Id = id,
            Metadata = new HueMetadata { Name = name, Archetype = archetype },
            Services = groupedLightId is null
                ? new List<HueResourceReference>()
                : new List<HueResourceReference>
                {
                    // A real area lists more than one service; the mapper has to pick the right one
                    // rather than take the first.
                    new() { Rid = "entertainment-x", Rtype = "entertainment_configuration" },
                    new() { Rid = groupedLightId, Rtype = "grouped_light" },
                },
        };

    private static HueSceneResource Scene(
        string id, string name, string groupId, string groupType, HueScenePalette? palette = null) =>
        new()
        {
            Id = id,
            Metadata = new HueMetadata { Name = name },
            Group = new HueResourceReference { Rid = groupId, Rtype = groupType },
            Palette = palette,
        };

    // ---- Areas ---------------------------------------------------------------

    [Fact]
    public void Rooms_and_zones_both_become_areas()
    {
        var areas = AreaMapper.BuildAreas(
            [AreaResource(LoungeId, "Lounge")],
            [AreaResource(ZoneId, "Downstairs")],
            []);

        Assert.Equal(["Downstairs", "Lounge"], areas.Select(a => a.Name));
        Assert.Equal(AreaKind.Zone, areas.Single(a => a.Name == "Downstairs").Kind);
        Assert.Equal(AreaKind.Room, areas.Single(a => a.Name == "Lounge").Kind);
    }

    [Fact]
    public void Areas_are_sorted_alphabetically_regardless_of_kind()
    {
        // Rooms and zones interleave in the menu; a zone does not sort after every room.
        var areas = AreaMapper.BuildAreas(
            [AreaResource("r1", "Zebra"), AreaResource("r2", "Attic")],
            [AreaResource("z1", "Middle")],
            []);

        Assert.Equal(["Attic", "Middle", "Zebra"], areas.Select(a => a.Name));
    }

    [Fact]
    public void An_area_carries_its_grouped_light_service_not_its_own_id()
    {
        // The distinction that makes "All off" work: switching an area addresses its grouped_light
        // service, which is a different resource from the area.
        var areas = AreaMapper.BuildAreas(
            [AreaResource(LoungeId, "Lounge", groupedLightId: "gl-lounge")], [], []);

        var lounge = Assert.Single(areas);
        Assert.Equal("gl-lounge", lounge.GroupedLightId);
        Assert.NotEqual(lounge.Id, lounge.GroupedLightId);
    }

    [Fact]
    public void An_area_with_no_grouped_light_service_has_none()
    {
        // Nothing to address "All off" to. Reported as null rather than guessed at.
        var areas = AreaMapper.BuildAreas(
            [AreaResource(LoungeId, "Lounge", groupedLightId: null)], [], []);

        Assert.Null(Assert.Single(areas).GroupedLightId);
    }

    [Fact]
    public void An_areas_archetype_is_carried_through_verbatim()
    {
        var areas = AreaMapper.BuildAreas(
            [AreaResource(LoungeId, "Lounge", archetype: "living_room")],
            [AreaResource(ZoneId, "Downstairs", archetype: "downstairs")],
            []);

        Assert.Equal("living_room", areas.Single(a => a.Name == "Lounge").Archetype);
        Assert.Equal("downstairs", areas.Single(a => a.Name == "Downstairs").Archetype);
    }

    [Fact]
    public void An_area_reporting_no_archetype_carries_null()
    {
        var areas = AreaMapper.BuildAreas([AreaResource(LoungeId, "Lounge", archetype: null)], [], []);

        Assert.Null(Assert.Single(areas).Archetype);
    }

    // ---- Scenes --------------------------------------------------------------

    [Fact]
    public void Scenes_attach_to_their_area_and_sort_by_name()
    {
        var areas = AreaMapper.BuildAreas(
            [AreaResource(LoungeId, "Lounge")],
            [],
            [Scene("s1", "Relax", LoungeId, "room"), Scene("s2", "Bright", LoungeId, "room")]);

        Assert.Equal(["Bright", "Relax"], Assert.Single(areas).Scenes.Select(s => s.Name));
    }

    [Fact]
    public void Each_area_gets_only_its_own_scenes()
    {
        var areas = AreaMapper.BuildAreas(
            [AreaResource(LoungeId, "Lounge"), AreaResource(HallwayId, "Hallway")],
            [],
            [Scene("s1", "Relax", LoungeId, "room"), Scene("s2", "Nightlight", HallwayId, "room")]);

        Assert.Equal(["Relax"], areas.Single(a => a.Name == "Lounge").Scenes.Select(s => s.Name));
        Assert.Equal(["Nightlight"], areas.Single(a => a.Name == "Hallway").Scenes.Select(s => s.Name));
    }

    [Fact]
    public void A_scene_belonging_to_a_zone_attaches_to_that_zone()
    {
        // Not a special case in v2 — a scene's group names a zone exactly as it would a room — but
        // worth pinning, because under v1 zones could not carry scenes this way at all.
        var areas = AreaMapper.BuildAreas(
            [AreaResource(LoungeId, "Lounge")],
            [AreaResource(ZoneId, "Downstairs")],
            [Scene("s1", "Evening", ZoneId, "zone")]);

        Assert.Equal(["Evening"], areas.Single(a => a.Name == "Downstairs").Scenes.Select(s => s.Name));
        Assert.Empty(areas.Single(a => a.Name == "Lounge").Scenes);
    }

    [Fact]
    public void A_scene_naming_an_area_the_bridge_did_not_return_is_dropped()
    {
        var areas = AreaMapper.BuildAreas(
            [AreaResource(LoungeId, "Lounge")], [], [Scene("s1", "Orphan", "no-such-area", "room")]);

        Assert.Empty(Assert.Single(areas).Scenes);
    }

    [Fact]
    public void A_scene_with_no_group_at_all_is_dropped_rather_than_throwing()
    {
        var scene = new HueSceneResource
        {
            Id = "s1",
            Metadata = new HueMetadata { Name = "Homeless" },
            Group = null,
        };

        var areas = AreaMapper.BuildAreas([AreaResource(LoungeId, "Lounge")], [], [scene]);

        Assert.Empty(Assert.Single(areas).Scenes);
    }

    [Fact]
    public void An_area_with_no_scenes_still_appears_with_an_empty_list()
    {
        // It still needs a submenu: "All off" has to remain reachable.
        var areas = AreaMapper.BuildAreas([AreaResource(LoungeId, "Lounge")], [], []);

        Assert.Empty(Assert.Single(areas).Scenes);
    }

    // ---- Swatches ------------------------------------------------------------

    [Fact]
    public void A_scenes_palette_is_carried_through_as_swatch_colours()
    {
        // sRGB's own red primary, so the expected output is fixed by the standard rather than by
        // this codebase's arithmetic.
        var palette = new HueScenePalette
        {
            Color =
            {
                new HuePaletteColor { Color = new HueColor { Xy = new HueXy { X = 0.64, Y = 0.33 } } },
            },
        };

        var areas = AreaMapper.BuildAreas(
            [AreaResource(LoungeId, "Lounge")], [], [Scene("s1", "Relax", LoungeId, "room", palette)]);

        var swatch = Assert.Single(Assert.Single(areas).Scenes).Swatch;
        Assert.Equal(255, Assert.Single(swatch).R);
    }

    [Fact]
    public void A_scene_with_no_palette_carries_an_empty_swatch_rather_than_null()
    {
        // The menu asks whether there is anything to draw; a null here would be a crash at the
        // point where an icon is being built, deep inside flyout construction.
        var areas = AreaMapper.BuildAreas(
            [AreaResource(LoungeId, "Lounge")], [], [Scene("s1", "Relax", LoungeId, "room")]);

        Assert.Empty(Assert.Single(Assert.Single(areas).Scenes).Swatch);
    }

    // ---- includeZones --------------------------------------------------------

    [Fact]
    public void IncludeZones_false_drops_zones_and_their_scenes()
    {
        var areas = AreaMapper.BuildAreas(
            [AreaResource(LoungeId, "Lounge")],
            [AreaResource(ZoneId, "Downstairs")],
            [Scene("s1", "Evening", ZoneId, "zone")],
            includeZones: false);

        Assert.Equal(["Lounge"], areas.Select(a => a.Name));
    }

    [Fact]
    public void IncludeZones_defaults_to_true()
    {
        var areas = AreaMapper.BuildAreas(
            [AreaResource(LoungeId, "Lounge")], [AreaResource(ZoneId, "Downstairs")], []);

        Assert.Equal(2, areas.Count);
    }

    [Fact]
    public void Two_areas_sharing_an_id_yield_a_menu_rather_than_an_exception()
    {
        // Rooms and zones arrive from two endpoints and are merged here, so nothing in the data
        // guarantees their ids cannot collide. Indexing with ToDictionary would throw, and this runs
        // while building the tray menu — one repeated id would replace every room and scene with
        // "Failed to load rooms: An item with the same key has already been added".
        var areas = AreaMapper.BuildAreas(
            [AreaResource(LoungeId, "Lounge")],
            [AreaResource(LoungeId, "Downstairs")],
            [Scene("s1", "Relax", LoungeId, "room")]);

        Assert.Equal(["Downstairs", "Lounge"], areas.Select(a => a.Name));
        // The scene lands on whichever area claimed the id first; the point is that it lands.
        Assert.Single(areas.SelectMany(a => a.Scenes));
    }

    [Fact]
    public void Areas_with_blank_ids_do_not_collide_into_an_exception()
    {
        var areas = AreaMapper.BuildAreas(
            [AreaResource("", "First"), AreaResource("", "Second")], [], []);

        Assert.Equal(["First", "Second"], areas.Select(a => a.Name));
    }

    [Fact]
    public void No_rooms_and_no_zones_yields_no_areas()
    {
        Assert.Empty(AreaMapper.BuildAreas([], [], [Scene("s1", "Relax", LoungeId, "room")]));
    }
}
