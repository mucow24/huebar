using HueBar.Core;

namespace HueBar.Tests;

public class AreaIconMapperTests
{
    /// <summary>
    /// Every archetype value Hue's schema defines for a room or zone, verbatim. Duplicated here on
    /// purpose: if the mapping table drifts from the bridge's vocabulary, that is exactly the bug
    /// worth catching, and a test that read the table it is testing would catch nothing.
    /// </summary>
    private static readonly string[] HueArchetypes =
    {
        "living_room", "kitchen", "dining", "bedroom", "kids_bedroom", "bathroom", "nursery",
        "recreation", "office", "gym", "hallway", "toilet", "front_door", "garage", "terrace",
        "garden", "driveway", "carport", "home", "downstairs", "upstairs", "top_floor",
        "attic", "guest_room", "staircase", "lounge", "man_cave", "computer", "studio", "music",
        "tv", "reading", "closet", "storage", "laundry_room", "balcony", "porch", "barbecue",
        "pool", "other",
    };

    [Fact]
    public void Every_documented_archetype_has_an_icon()
    {
        var unmapped = HueArchetypes
            .Where(a => AreaIconMapper.ForArchetype(a) == AreaIcon.LightGroup)
            .ToList();

        Assert.Empty(unmapped);
    }

    [Fact]
    public void The_table_maps_nothing_that_is_not_an_archetype()
    {
        // The other direction: a typo'd key would sit in the table forever, matching nothing,
        // while the archetype it was meant to cover silently fell through to LightGroup.
        var strays = AreaIconMapper.KnownArchetypes
            .Where(k => !HueArchetypes.Contains(k, StringComparer.OrdinalIgnoreCase))
            .ToList();

        Assert.Empty(strays);
    }

    [Fact]
    public void Every_archetype_gets_its_own_icon()
    {
        // Forty archetypes, forty distinct icons — no two areas in a house look alike in the menu.
        var icons = HueArchetypes.Select(AreaIconMapper.ForArchetype).ToList();

        Assert.Equal(icons.Count, icons.Distinct().Count());
    }

    [Theory]
    [InlineData("bedroom", AreaIcon.Bed)]
    [InlineData("kids_bedroom", AreaIcon.SingleBed)]
    [InlineData("guest_room", AreaIcon.Hotel)]
    [InlineData("bathroom", AreaIcon.Bathtub)]
    [InlineData("living_room", AreaIcon.Chair)]
    [InlineData("lounge", AreaIcon.LocalBar)]
    [InlineData("man_cave", AreaIcon.SportsBar)]
    [InlineData("kitchen", AreaIcon.Skillet)]
    [InlineData("office", AreaIcon.Work)]
    [InlineData("laundry_room", AreaIcon.LocalLaundryService)]
    [InlineData("garden", AreaIcon.LocalFlorist)]
    [InlineData("top_floor", AreaIcon.VerticalAlignTop)]
    [InlineData("other", AreaIcon.Lightbulb)]
    public void Archetypes_map_to_the_chosen_icon(string archetype, AreaIcon expected)
    {
        Assert.Equal(expected, AreaIconMapper.ForArchetype(archetype));
    }

    [Theory]
    [InlineData("bedroom")]
    [InlineData("BEDROOM")]
    [InlineData("BeDrOoM")]
    public void Archetype_matching_ignores_case(string archetype)
    {
        // The bridge's capitalisation is not worth trusting to the letter across firmware.
        Assert.Equal(AreaIcon.Bed, AreaIconMapper.ForArchetype(archetype));
    }

    [Theory]
    [InlineData(" bedroom")]
    [InlineData("bedroom ")]
    [InlineData("  laundry_room  ")]
    public void Surrounding_whitespace_does_not_break_a_match(string archetype)
    {
        Assert.NotEqual(AreaIcon.LightGroup, AreaIconMapper.ForArchetype(archetype));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("sauna")]
    [InlineData("bed room")]
    [InlineData("Living room")] // the v1 spelling: a real archetype is snake_case
    public void Anything_unrecognised_falls_back_to_the_light_group(string? archetype)
    {
        // Hue may add archetypes we have never heard of, and an area may report none at all. Both
        // deserve an icon rather than a hole in the column.
        Assert.Equal(AreaIcon.LightGroup, AreaIconMapper.ForArchetype(archetype));
    }

    [Fact]
    public void A_zone_gets_a_real_icon_from_its_own_archetype()
    {
        // The visible gain over v1. There, zones carried no classification and every one of them
        // fell back to the generic icon; in v2 they are archetyped exactly like rooms.
        var zone = new Area
        {
            Id = "z1",
            Name = "Downstairs lamps",
            Kind = AreaKind.Zone,
            Archetype = "downstairs",
        };

        Assert.Equal(AreaIcon.South, AreaIconMapper.ForArea(zone));
    }

    [Fact]
    public void An_area_with_no_archetype_still_gets_an_icon()
    {
        var area = new Area { Id = "1", Name = "Somewhere", Kind = AreaKind.Room, Archetype = null };

        Assert.Equal(AreaIcon.LightGroup, AreaIconMapper.ForArea(area));
    }

    [Fact]
    public void The_area_name_has_no_influence_at_all()
    {
        // The whole point of using archetype: renaming an area cannot change its icon, and one
        // whose name contradicts its archetype follows the bridge rather than the label.
        var area = new Area
        {
            Id = "1",
            Name = "Mike's cave",
            Kind = AreaKind.Room,
            Archetype = "bedroom",
        };

        Assert.Equal(AreaIcon.Bed, AreaIconMapper.ForArea(area));
    }
}
