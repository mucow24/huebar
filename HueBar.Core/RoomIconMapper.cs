namespace HueBar.Core;

/// <summary>
/// An icon for a room, named rather than encoded. Core has no business knowing font codepoints or
/// path data — those belong to whichever artwork the UI layer ships, and pinning them here would
/// put a rendering detail in the one project that is supposed to be testable without a renderer.
/// The names are Material Symbols icon names.
/// </summary>
public enum RoomIcon
{
    Bed,
    SingleBed,
    Crib,
    Hotel,
    Bathtub,
    Wc,
    Chair,
    LocalBar,
    SportsBar,
    Tv,
    SportsEsports,
    MenuBook,
    MusicNote,
    DesktopWindows,
    Palette,
    Work,
    Skillet,
    ForkSpoon,
    OutdoorGrill,
    WallLamp,
    Floor,
    South,
    North,
    VerticalAlignTop,
    Roofing,
    DoorFront,
    GarageDoor,
    GarageDoorOpen,
    DirectionsCar,
    LocalFlorist,
    Deck,
    Balcony,
    Light,
    Pool,
    Checkroom,
    Package2,
    LocalLaundryService,
    Exercise,
    Cottage,
    Lightbulb,

    /// <summary>Shown for anything the bridge does not classify — every Zone, and any Room whose
    /// class is missing or not one Hue documents.</summary>
    LightGroup,
}

/// <summary>
/// Picks an icon for a room from the <c>class</c> the bridge reports for it.
///
/// <para>This is deliberately not a guess at the room's name. Hue's v1 groups API gives each Room
/// a <c>class</c> drawn from a closed, documented set of forty values, which is exact, survives
/// the user renaming "Bedroom" to "Mike's cave", and works regardless of the language the room was
/// named in. Matching names would be all three of approximate, brittle and English-only.</para>
///
/// <para>Zones carry no class in v1, so they fall to <see cref="RoomIcon.LightGroup"/> — as does
/// any Room whose class is absent or unrecognised. There is no null case: every entry in the menu
/// gets an icon, and an unfamiliar class degrades to something honest rather than to nothing.</para>
/// </summary>
public static class RoomIconMapper
{
    // Keyed by Hue's exact documented class strings. Case-insensitive because the bridge's
    // capitalisation is not worth trusting to the letter across firmware revisions.
    private static readonly Dictionary<string, RoomIcon> ByClass = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Living room"]  = RoomIcon.Chair,
        ["Kitchen"]      = RoomIcon.Skillet,
        ["Dining"]       = RoomIcon.ForkSpoon,
        ["Bedroom"]      = RoomIcon.Bed,
        ["Kids bedroom"] = RoomIcon.SingleBed,
        ["Bathroom"]     = RoomIcon.Bathtub,
        ["Nursery"]      = RoomIcon.Crib,
        ["Recreation"]   = RoomIcon.SportsEsports,
        ["Office"]       = RoomIcon.Work,
        ["Gym"]          = RoomIcon.Exercise,
        ["Hallway"]      = RoomIcon.WallLamp,
        ["Toilet"]       = RoomIcon.Wc,
        ["Front door"]   = RoomIcon.DoorFront,
        ["Garage"]       = RoomIcon.GarageDoor,
        ["Terrace"]      = RoomIcon.Deck,
        ["Garden"]       = RoomIcon.LocalFlorist,
        ["Driveway"]     = RoomIcon.DirectionsCar,
        ["Carport"]      = RoomIcon.GarageDoorOpen,
        ["Other"]        = RoomIcon.Lightbulb,
        ["Home"]         = RoomIcon.Cottage,
        ["Downstairs"]   = RoomIcon.South,
        ["Upstairs"]     = RoomIcon.North,
        ["Top floor"]    = RoomIcon.VerticalAlignTop,
        ["Attic"]        = RoomIcon.Roofing,
        ["Guest room"]   = RoomIcon.Hotel,
        ["Staircase"]    = RoomIcon.Floor,
        ["Lounge"]       = RoomIcon.LocalBar,
        ["Man cave"]     = RoomIcon.SportsBar,
        ["Computer"]     = RoomIcon.DesktopWindows,
        ["Studio"]       = RoomIcon.Palette,
        ["Music"]        = RoomIcon.MusicNote,
        ["TV"]           = RoomIcon.Tv,
        ["Reading"]      = RoomIcon.MenuBook,
        ["Closet"]       = RoomIcon.Checkroom,
        ["Storage"]      = RoomIcon.Package2,
        ["Laundry room"] = RoomIcon.LocalLaundryService,
        ["Balcony"]      = RoomIcon.Balcony,
        ["Porch"]        = RoomIcon.Light,
        ["Barbecue"]     = RoomIcon.OutdoorGrill,
        ["Pool"]         = RoomIcon.Pool,
    };

    /// <summary>Every class this maps, for tests that need to assert the table is complete.</summary>
    public static IReadOnlyCollection<string> KnownClasses => ByClass.Keys;

    /// <summary>
    /// The icon for a Hue room <c>class</c>. Never null: anything unrecognised, empty or absent
    /// gets <see cref="RoomIcon.LightGroup"/>.
    /// </summary>
    public static RoomIcon ForClass(string? hueClass) =>
        hueClass is not null && ByClass.TryGetValue(hueClass.Trim(), out var icon)
            ? icon
            : RoomIcon.LightGroup;

    /// <summary>The icon for a room, from the class the bridge reported for it.</summary>
    public static RoomIcon ForRoom(Room room) => ForClass(room.Class);
}
