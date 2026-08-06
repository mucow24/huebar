using HueBar.Core;

namespace HueBar.Tests;

public class RoomIconMapperTests
{
    /// <summary>
    /// Every <c>class</c> value Hue documents for a group, verbatim. Duplicated here on purpose:
    /// if the mapping table drifts from the bridge's vocabulary, that is exactly the bug worth
    /// catching, and a test that read the table it is testing would catch nothing.
    /// </summary>
    private static readonly string[] HueRoomClasses =
    {
        "Living room", "Kitchen", "Dining", "Bedroom", "Kids bedroom", "Bathroom", "Nursery",
        "Recreation", "Office", "Gym", "Hallway", "Toilet", "Front door", "Garage", "Terrace",
        "Garden", "Driveway", "Carport", "Other", "Home", "Downstairs", "Upstairs", "Top floor",
        "Attic", "Guest room", "Staircase", "Lounge", "Man cave", "Computer", "Studio", "Music",
        "TV", "Reading", "Closet", "Storage", "Laundry room", "Balcony", "Porch", "Barbecue",
        "Pool",
    };

    [Fact]
    public void Every_documented_hue_class_has_an_icon()
    {
        var unmapped = HueRoomClasses
            .Where(c => RoomIconMapper.ForClass(c) == RoomIcon.LightGroup)
            .ToList();

        Assert.Empty(unmapped);
    }

    [Fact]
    public void The_table_maps_nothing_that_is_not_a_hue_class()
    {
        // The other direction: a typo'd key would sit in the table forever, matching nothing,
        // while the class it was meant to cover silently fell through to LightGroup.
        var strays = RoomIconMapper.KnownClasses
            .Where(k => !HueRoomClasses.Contains(k, StringComparer.OrdinalIgnoreCase))
            .ToList();

        Assert.Empty(strays);
    }

    [Fact]
    public void Every_room_class_gets_its_own_icon()
    {
        // Forty classes, forty distinct icons — no two rooms in a house look alike in the menu.
        var icons = HueRoomClasses.Select(RoomIconMapper.ForClass).ToList();

        Assert.Equal(icons.Count, icons.Distinct().Count());
    }

    [Theory]
    [InlineData("Bedroom", RoomIcon.Bed)]
    [InlineData("Kids bedroom", RoomIcon.SingleBed)]
    [InlineData("Guest room", RoomIcon.Hotel)]
    [InlineData("Bathroom", RoomIcon.Bathtub)]
    [InlineData("Living room", RoomIcon.Chair)]
    [InlineData("Lounge", RoomIcon.LocalBar)]
    [InlineData("Man cave", RoomIcon.SportsBar)]
    [InlineData("Kitchen", RoomIcon.Skillet)]
    [InlineData("Office", RoomIcon.Work)]
    [InlineData("Laundry room", RoomIcon.LocalLaundryService)]
    [InlineData("Garden", RoomIcon.LocalFlorist)]
    [InlineData("Top floor", RoomIcon.VerticalAlignTop)]
    [InlineData("Other", RoomIcon.Lightbulb)]
    public void Classes_map_to_the_chosen_icon(string hueClass, RoomIcon expected)
    {
        Assert.Equal(expected, RoomIconMapper.ForClass(hueClass));
    }

    [Theory]
    [InlineData("bedroom")]
    [InlineData("BEDROOM")]
    [InlineData("BeDrOoM")]
    public void Class_matching_ignores_case(string hueClass)
    {
        // The bridge's capitalisation is not worth trusting to the letter across firmware.
        Assert.Equal(RoomIcon.Bed, RoomIconMapper.ForClass(hueClass));
    }

    [Theory]
    [InlineData(" Bedroom")]
    [InlineData("Bedroom ")]
    [InlineData("  Laundry room  ")]
    public void Surrounding_whitespace_does_not_break_a_match(string hueClass)
    {
        Assert.NotEqual(RoomIcon.LightGroup, RoomIconMapper.ForClass(hueClass));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Sauna")]
    [InlineData("Bed room")]
    public void Anything_unclassified_falls_back_to_the_light_group(string? hueClass)
    {
        // Zones report no class at all, and Hue may add classes we have never heard of. Both
        // deserve an icon rather than a hole in the column.
        Assert.Equal(RoomIcon.LightGroup, RoomIconMapper.ForClass(hueClass));
    }

    [Fact]
    public void A_zone_gets_the_light_group_icon()
    {
        // The end-to-end version of the above: BuildRooms leaves Class null for a Zone.
        var zone = new Room { Id = "7", Name = "Downstairs lamps", Class = null };

        Assert.Equal(RoomIcon.LightGroup, RoomIconMapper.ForRoom(zone));
    }

    [Fact]
    public void The_room_name_has_no_influence_at_all()
    {
        // The whole point of using class: renaming a room cannot change its icon, and a room whose
        // name contradicts its class follows the bridge rather than the label.
        var room = new Room { Id = "1", Name = "Mike's cave", Class = "Bedroom" };

        Assert.Equal(RoomIcon.Bed, RoomIconMapper.ForRoom(room));
    }
}
