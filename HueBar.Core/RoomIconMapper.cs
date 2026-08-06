using System.Text.RegularExpressions;

namespace HueBar.Core;

/// <summary>
/// An icon for a room, named rather than encoded. Core has no business knowing font codepoints —
/// those belong to whichever font the UI layer actually ships, and pinning them here would put a
/// rendering detail in the one project that is supposed to be testable without a renderer.
/// The names are Material Symbols icon names.
/// </summary>
public enum RoomIcon
{
    Bed,
    Bathtub,
    ForkSpoon,
    Chair,
    Tv,
    Kitchen,
    Desk,
    WallLamp,
    Checkroom,
    Garage,
    Laundry,
    NestCamFloodlight,
}

/// <summary>
/// Picks an icon for a room from its name.
///
/// The bridge does not tell us what a room *is* in any form we use here, so this matches the
/// user's own naming: "Master Bedroom" gets a bed, "Upstairs Bathroom" gets a bath. Matching is
/// case-insensitive and substring-based, so it survives the qualifiers people actually put in
/// room names. Rules are regexes, so a keyword short enough to hide inside an unrelated word can
/// defend itself with <c>\b</c> — see "Den" below.
///
/// <para><b>Order is significant.</b> The first rule that matches wins, so the table below is a
/// priority list, not a set. Rooms whose names contain two keywords ("Kitchen &amp; Dining") get
/// the earlier one; that is deliberate and not worth agonising over, since either icon is
/// defensible.</para>
/// </summary>
public static class RoomIconMapper
{
    // Compiled once: BuildRooms runs on every refresh, and a room list is walked in full each time.
    private static readonly (Regex Pattern, RoomIcon Icon)[] Rules =
    {
        // ---- Overriding rules -------------------------------------------------------------
        // These three win wherever they appear, because what they name is what the room *is*,
        // whatever else the name mentions. A laundry closet is a closet, not a laundry; an
        // outdoor bath is a bath, not a patio. Their order relative to each other matters for
        // exactly that reason: "Outdoor bath" has to reach the bath rule first.
        (Rule("Closet"),   RoomIcon.Checkroom),

        // "Bath", not "Bathroom": it still catches every bathroom, and it additionally catches
        // the ensuites and outdoor baths that never spell the longer word.
        (Rule("Bath"),     RoomIcon.Bathtub),

        (Rule("Outdoor"),  RoomIcon.NestCamFloodlight),

        // ---- Everything else --------------------------------------------------------------
        // These keywords do not realistically co-occur, so their relative order decides little.
        (Rule("Bedroom"),  RoomIcon.Bed),
        (Rule("Dining"),   RoomIcon.ForkSpoon),
        (Rule("Living"),   RoomIcon.Chair),
        (Rule("Family"),   RoomIcon.Chair),

        // Word-bounded, unlike every other rule. "Den" is three letters and sits inside "Garden",
        // which Hue ships as a stock room class, so a plain substring match hands gardens a
        // television. The boundaries are cheap here because nobody writes "Den" joined to another
        // word; they would be actively wrong on, say, "Bedroom2", which is why the rest stay loose.
        (Rule(@"\bDen\b"), RoomIcon.Tv),

        (Rule("Kitchen"),  RoomIcon.Kitchen),
        (Rule("Office"),   RoomIcon.Desk),
        (Rule("Hall"),     RoomIcon.WallLamp),
        (Rule("Garage"),   RoomIcon.Garage),
        (Rule("Laundry"),  RoomIcon.Laundry),
        (Rule("Basement"), RoomIcon.Tv),
    };

    private static Regex Rule(string keyword) =>
        new(keyword, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>
    /// The icon for <paramref name="roomName"/>, or <c>null</c> when nothing matches — a room the
    /// table has no opinion about gets no icon rather than a wrong one.
    /// </summary>
    public static RoomIcon? ForRoomName(string? roomName)
    {
        if (string.IsNullOrWhiteSpace(roomName))
            return null;

        foreach (var (pattern, icon) in Rules)
            if (pattern.IsMatch(roomName))
                return icon;

        return null;
    }
}
