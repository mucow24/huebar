namespace HueBar.Core;

/// <summary>Whether an area is one of the bridge's rooms or one of its zones.</summary>
public enum AreaKind
{
    Room,
    Zone,
}

/// <summary>
/// A room or zone with the scenes that belong to it, ready to render as a tray submenu.
///
/// <para>One type covers both because v2 makes them the same thing: identical fields, the same
/// archetype vocabulary, and each with exactly one <c>grouped_light</c> to switch it. Calling a
/// zone a "room" would be the only distortion, so it is called neither.</para>
/// </summary>
public sealed class Area
{
    /// <summary>The room or zone resource id (a v2 UUID).</summary>
    public required string Id { get; init; }

    public required string Name { get; init; }

    /// <summary>
    /// Whether the bridge calls this a room or a zone. Nothing in the menu treats them differently
    /// — that is the point of one type — but the distinction is the whole reason this type exists,
    /// and dropping it would leave <see cref="Area"/> reading as room-only. Currently asserted by
    /// the mapper's tests rather than branched on anywhere.
    /// </summary>
    public required AreaKind Kind { get; init; }

    /// <summary>The bridge's own classification, from the forty snake_case values Hue documents
    /// (<c>living_room</c>, <c>guest_room</c>, …). Decides the icon — see
    /// <see cref="AreaIconMapper"/>. Null when the bridge reports none.</summary>
    public string? Archetype { get; init; }

    /// <summary>
    /// The <c>grouped_light</c> service that switches this whole area — a *different* id from
    /// <see cref="Id"/>, and the only thing "all off" can be addressed to.
    ///
    /// <para>Null when the area exposes no such service. Every room and zone on real hardware has
    /// one, but an area with nothing in it is the bridge's to define, not ours to assume: the menu
    /// omits "All off" rather than offering a control with nowhere to send it.</para>
    /// </summary>
    public string? GroupedLightId { get; init; }

    public List<SceneRef> Scenes { get; } = new();
}

/// <summary>A scene, addressed directly. v2 recalls the scene resource itself, so nothing here
/// needs to remember which area it came from.</summary>
public sealed class SceneRef
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    /// <summary>
    /// The colours this scene was designed around, already converted to sRGB — see
    /// <see cref="SceneSwatch"/>. Empty when the bridge reports no palette, which the menu shows as
    /// no swatch rather than as a black one.
    /// </summary>
    public IReadOnlyList<SwatchColor> Swatch { get; init; } = [];
}

/// <summary>
/// Turns the bridge's rooms, zones and scenes into the sorted areas the tray menu is built from.
///
/// <para>v2 is a graph: an area references its services, a scene references its area. This walks
/// those references — it does not reconstruct a table. The whole input arrives in three requests
/// with every id already inside its own object, so there is no key-to-value reunification step and
/// no scene "type" to filter on the way v1's <c>GroupScene</c> required.</para>
/// </summary>
public static class AreaMapper
{
    /// <param name="rooms">GET /clip/v2/resource/room</param>
    /// <param name="zones">GET /clip/v2/resource/zone</param>
    /// <param name="scenes">GET /clip/v2/resource/scene</param>
    /// <param name="includeZones">When false, zones are left out of the menu entirely.</param>
    public static List<Area> BuildAreas(
        IEnumerable<HueArea> rooms,
        IEnumerable<HueArea> zones,
        IEnumerable<HueSceneResource> scenes,
        bool includeZones = true)
    {
        var areas = new List<Area>();

        foreach (var room in rooms)
            areas.Add(ToArea(room, AreaKind.Room));

        if (includeZones)
            foreach (var zone in zones)
                areas.Add(ToArea(zone, AreaKind.Zone));

        // One pass over the scenes, indexed by the area they point at. A scene names its area; the
        // area does not list its scenes, so this direction is the only one the data supports.
        //
        // TryAdd rather than ToDictionary: rooms and zones arrive from two separate endpoints and
        // are merged here, so nothing in the data guarantees their ids cannot collide. ToDictionary
        // throws on a duplicate, and this runs while building the menu — a single repeated or blank
        // id would take the whole thing down with "An item with the same key has already been
        // added", which says nothing about a bridge. A duplicate simply keeps its first area.
        var byAreaId = new Dictionary<string, Area>(StringComparer.Ordinal);
        foreach (var area in areas)
            byAreaId.TryAdd(area.Id, area);

        foreach (var scene in scenes)
        {
            if (scene.Group is not { } group)
                continue;
            if (byAreaId.TryGetValue(group.Rid, out var area))
                area.Scenes.Add(new SceneRef
                {
                    Id = scene.Id,
                    Name = scene.Metadata.Name,
                    Swatch = SceneSwatch.ForScene(scene),
                });
        }

        foreach (var area in areas)
            area.Scenes.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

        areas.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return areas;
    }

    private static Area ToArea(HueArea resource, AreaKind kind) => new()
    {
        Id = resource.Id,
        Name = resource.Metadata.Name,
        Kind = kind,
        Archetype = resource.Metadata.Archetype,
        GroupedLightId = GroupedLightIdOf(resource),
    };

    /// <summary>
    /// The area's <c>grouped_light</c> service id, or null if it has none.
    /// </summary>
    private static string? GroupedLightIdOf(HueArea resource) =>
        resource.Services
            .FirstOrDefault(s => string.Equals(s.Rtype, "grouped_light", StringComparison.Ordinal))
            ?.Rid;
}
