namespace HueBar.Core;

/// <summary>
/// An icon for an area, named rather than encoded. Core has no business knowing font codepoints or
/// path data — those belong to whichever artwork the UI layer ships, and pinning them here would
/// put a rendering detail in the one project that is supposed to be testable without a renderer.
/// The names are Material Symbols icon names.
/// </summary>
public enum AreaIcon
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

    /// <summary>Shown for any area whose archetype is missing or not one Hue documents.</summary>
    LightGroup,
}

/// <summary>
/// Picks an icon for an area from the <c>archetype</c> the bridge reports for it.
///
/// <para>This is deliberately not a guess at the area's name. v2 gives every room *and* zone an
/// archetype drawn from a closed set of forty values, which is exact, survives the user renaming
/// "Bedroom" to "Mike's cave", and works regardless of the language it was named in. Matching names
/// would be all three of approximate, brittle and English-only.</para>
///
/// <para>Zones are the visible gain over v1, where they carried no classification at all and every
/// one of them fell back to the generic icon. In v2 they are archetyped like rooms and come out of
/// this mapper with the same specificity.</para>
///
/// <para>There is no null case: an absent or unrecognised archetype degrades to
/// <see cref="AreaIcon.LightGroup"/>, so every menu entry gets an icon and an unfamiliar value
/// reads as honest rather than as nothing.</para>
/// </summary>
public static class AreaIconMapper
{
    // Keyed by the exact archetype values from Hue's schema. Case-insensitive because the bridge's
    // capitalisation is not worth trusting to the letter across firmware revisions.
    private static readonly Dictionary<string, AreaIcon> ByArchetype = new(StringComparer.OrdinalIgnoreCase)
    {
        ["living_room"]  = AreaIcon.Chair,
        ["kitchen"]      = AreaIcon.Skillet,
        ["dining"]       = AreaIcon.ForkSpoon,
        ["bedroom"]      = AreaIcon.Bed,
        ["kids_bedroom"] = AreaIcon.SingleBed,
        ["bathroom"]     = AreaIcon.Bathtub,
        ["nursery"]      = AreaIcon.Crib,
        ["recreation"]   = AreaIcon.SportsEsports,
        ["office"]       = AreaIcon.Work,
        ["gym"]          = AreaIcon.Exercise,
        ["hallway"]      = AreaIcon.WallLamp,
        ["toilet"]       = AreaIcon.Wc,
        ["front_door"]   = AreaIcon.DoorFront,
        ["garage"]       = AreaIcon.GarageDoor,
        ["terrace"]      = AreaIcon.Deck,
        ["garden"]       = AreaIcon.LocalFlorist,
        ["driveway"]     = AreaIcon.DirectionsCar,
        ["carport"]      = AreaIcon.GarageDoorOpen,
        ["home"]         = AreaIcon.Cottage,
        ["downstairs"]   = AreaIcon.South,
        ["upstairs"]     = AreaIcon.North,
        ["top_floor"]    = AreaIcon.VerticalAlignTop,
        ["attic"]        = AreaIcon.Roofing,
        ["guest_room"]   = AreaIcon.Hotel,
        ["staircase"]    = AreaIcon.Floor,
        ["lounge"]       = AreaIcon.LocalBar,
        ["man_cave"]     = AreaIcon.SportsBar,
        ["computer"]     = AreaIcon.DesktopWindows,
        ["studio"]       = AreaIcon.Palette,
        ["music"]        = AreaIcon.MusicNote,
        ["tv"]           = AreaIcon.Tv,
        ["reading"]      = AreaIcon.MenuBook,
        ["closet"]       = AreaIcon.Checkroom,
        ["storage"]      = AreaIcon.Package2,
        ["laundry_room"] = AreaIcon.LocalLaundryService,
        ["balcony"]      = AreaIcon.Balcony,
        ["porch"]        = AreaIcon.Light,
        ["barbecue"]     = AreaIcon.OutdoorGrill,
        ["pool"]         = AreaIcon.Pool,
        ["other"]        = AreaIcon.Lightbulb,
    };

    /// <summary>Every archetype this maps, for tests that need to assert the table is complete
    /// against Hue's published set.</summary>
    public static IReadOnlyCollection<string> KnownArchetypes => ByArchetype.Keys;

    /// <summary>
    /// The icon for a Hue area archetype. Never null: anything unrecognised, empty or absent gets
    /// <see cref="AreaIcon.LightGroup"/>.
    /// </summary>
    public static AreaIcon ForArchetype(string? archetype) =>
        archetype is not null && ByArchetype.TryGetValue(archetype.Trim(), out var icon)
            ? icon
            : AreaIcon.LightGroup;

    /// <summary>The icon for an area, from the archetype the bridge reported for it.</summary>
    public static AreaIcon ForArea(Area area) => ForArchetype(area.Archetype);
}
