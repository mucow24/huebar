using HueBar.Core;

namespace HueBar.Tests;

public class RoomIconMapperTests
{
    [Theory]
    [InlineData("Bedroom", RoomIcon.Bed)]
    [InlineData("Bathroom", RoomIcon.Bathtub)]
    [InlineData("Dining", RoomIcon.ForkSpoon)]
    [InlineData("Living", RoomIcon.Chair)]
    [InlineData("Family", RoomIcon.Chair)]
    [InlineData("Den", RoomIcon.Tv)]
    [InlineData("Kitchen", RoomIcon.Kitchen)]
    [InlineData("Office", RoomIcon.Desk)]
    [InlineData("Hall", RoomIcon.WallLamp)]
    [InlineData("Closet", RoomIcon.Checkroom)]
    [InlineData("Garage", RoomIcon.Garage)]
    [InlineData("Laundry", RoomIcon.Laundry)]
    [InlineData("Outdoor", RoomIcon.NestCamFloodlight)]
    [InlineData("Basement", RoomIcon.Tv)]
    public void Each_keyword_maps_to_its_icon(string roomName, RoomIcon expected)
    {
        Assert.Equal(expected, RoomIconMapper.ForRoomName(roomName));
    }

    [Theory]
    [InlineData("BEDROOM")]
    [InlineData("bedroom")]
    [InlineData("BeDrOoM")]
    public void Matching_ignores_case(string roomName)
    {
        Assert.Equal(RoomIcon.Bed, RoomIconMapper.ForRoomName(roomName));
    }

    [Theory]
    [InlineData("Master Bedroom")]
    [InlineData("Bedroom 2")]
    [InlineData("Kids' Bedroom (upstairs)")]
    public void Qualifiers_around_the_keyword_do_not_break_the_match(string roomName)
    {
        // Nobody names a room exactly "Bedroom" when they have three of them, so substring
        // matching is the whole point — an exact-match table would miss almost every real house.
        Assert.Equal(RoomIcon.Bed, RoomIconMapper.ForRoomName(roomName));
    }

    [Fact]
    public void When_two_keywords_match_the_earlier_rule_wins()
    {
        // "Dining" is ahead of "Kitchen" in the table, so an open-plan room named for both gets
        // the fork and spoon. Either icon would be defensible; what matters is that it is stable.
        Assert.Equal(RoomIcon.ForkSpoon, RoomIconMapper.ForRoomName("Kitchen & Dining"));
        Assert.Equal(RoomIcon.ForkSpoon, RoomIconMapper.ForRoomName("Dining & Kitchen"));
    }

    [Theory]
    [InlineData("Laundry Closet")]
    [InlineData("Hall Closet")]
    [InlineData("Bathroom Closet")]
    [InlineData("Closet")]
    public void A_closet_is_a_closet_whatever_else_the_name_says(string roomName)
    {
        // Closet outranks everything: what the room contains is a rail of clothes regardless of
        // which room it opens off. Note "Bathroom Closet" — this beats the bath rule too.
        Assert.Equal(RoomIcon.Checkroom, RoomIconMapper.ForRoomName(roomName));
    }

    [Theory]
    [InlineData("Outdoor Bath")]
    [InlineData("Outdoor bathroom")]
    public void A_bath_outranks_outdoors(string roomName)
    {
        // The one case where two overriding rules collide, and the reason bath sits above outdoor.
        Assert.Equal(RoomIcon.Bathtub, RoomIconMapper.ForRoomName(roomName));
    }

    [Theory]
    [InlineData("Outdoor")]
    [InlineData("Outdoor Lights")]
    [InlineData("Outdoors")]
    public void Outdoors_without_a_bath_still_gets_the_floodlight(string roomName)
    {
        Assert.Equal(RoomIcon.NestCamFloodlight, RoomIconMapper.ForRoomName(roomName));
    }

    [Theory]
    [InlineData("Bathroom")]
    [InlineData("Master Bath")]
    [InlineData("Ensuite Bath")]
    [InlineData("Bath")]
    public void Bath_matches_with_or_without_the_room_suffix(string roomName)
    {
        // The rule is "Bath" rather than "Bathroom" precisely so the short forms land too.
        Assert.Equal(RoomIcon.Bathtub, RoomIconMapper.ForRoomName(roomName));
    }

    [Theory]
    [InlineData("Studio")]
    [InlineData("Attic")]
    [InlineData("Zone: everything")]
    public void An_unrecognised_room_gets_no_icon_rather_than_a_wrong_one(string roomName)
    {
        Assert.Null(RoomIconMapper.ForRoomName(roomName));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_missing_name_gets_no_icon(string? roomName)
    {
        Assert.Null(RoomIconMapper.ForRoomName(roomName));
    }

    [Theory]
    [InlineData("Garden")]
    [InlineData("Back Garden")]
    [InlineData("Garden Room")]
    public void A_garden_is_not_a_den(string roomName)
    {
        // "Den" is a substring of "Garden", and Hue ships "Garden" as a stock room class, so
        // before the Den rule was word-bounded every garden in the house got a television.
        Assert.Null(RoomIconMapper.ForRoomName(roomName));
    }

    [Theory]
    [InlineData("Den")]
    [InlineData("The Den")]
    [InlineData("Den / Office")]
    [InlineData("BASEMENT DEN")]
    public void Word_bounding_Den_does_not_stop_it_matching_an_actual_den(string roomName)
    {
        Assert.Equal(RoomIcon.Tv, RoomIconMapper.ForRoomName(roomName));
    }
}
