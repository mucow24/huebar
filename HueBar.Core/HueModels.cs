using System.Text.Json;
using System.Text.Json.Serialization;

namespace HueBar.Core;

/// <summary>A bridge returned by the cloud discovery endpoint (https://discovery.meethue.com/).</summary>
public sealed class DiscoveredBridge
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("internalipaddress")] public string? InternalIpAddress { get; set; }
    [JsonPropertyName("port")] public int Port { get; set; }
}

// ---------------------------------------------------------------------------
// CLIP v2 resources
//
// Every v2 response is the same envelope — {"errors":[...], "data":[...]} — and every resource
// carries its own id rather than being keyed by one. That is the shape difference that ripples
// through the whole client: v1 handed back dictionaries, v2 hands back lists of self-describing
// objects, and nothing needs to reunite a key with its value.
// ---------------------------------------------------------------------------

/// <summary>The envelope every CLIP v2 response arrives in.</summary>
/// <typeparam name="T">The resource type in <c>data</c>.</typeparam>
public sealed class HueResponse<T>
{
    [JsonPropertyName("errors")] public List<HueErrorEntry> Errors { get; set; } = new();
    [JsonPropertyName("data")] public List<T> Data { get; set; } = new();
}

/// <summary>
/// One entry in a v2 response's <c>errors</c> array.
///
/// <para>v2 reports failure as a human-readable description with no error code, which is why
/// nothing here has a numeric type. v1's numbered errors survive only in
/// <see cref="HueApiResponse"/>, on the one endpoint that is still v1-shaped.</para>
/// </summary>
public sealed class HueErrorEntry
{
    [JsonPropertyName("description")] public string? Description { get; set; }
}

/// <summary>
/// A pointer from one resource to another: <c>{"rid": "...", "rtype": "room"}</c>.
///
/// <para>v2 is a graph rather than a set of tables. A room does not contain its lights or its
/// scenes; it references services, and scenes reference it back. Following those references is
/// what <see cref="AreaMapper"/> does.</para>
/// </summary>
public sealed class HueResourceReference
{
    [JsonPropertyName("rid")] public string Rid { get; set; } = "";
    [JsonPropertyName("rtype")] public string Rtype { get; set; } = "";
}

/// <summary>The user-facing naming on a resource.</summary>
public sealed class HueMetadata
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";

    /// <summary>One of the forty values Hue documents for a room or zone, in snake_case
    /// (<c>living_room</c>, <c>guest_room</c>, …). Absent on resources that have no archetype.</summary>
    [JsonPropertyName("archetype")] public string? Archetype { get; set; }
}

/// <summary>
/// A room or a zone. One type for both because v2 gives them an identical shape — same fields,
/// same archetype vocabulary, each with exactly one <c>grouped_light</c> service. v1 forced them
/// apart (zones carried no class at all); nothing here needs to.
/// </summary>
public sealed class HueArea
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("metadata")] public HueMetadata Metadata { get; set; } = new();

    /// <summary>What can be actuated on this area. The <c>grouped_light</c> entry is the handle for
    /// switching the whole area, and its id is *not* the area's own id.</summary>
    [JsonPropertyName("services")] public List<HueResourceReference> Services { get; set; } = new();

    [JsonPropertyName("children")] public List<HueResourceReference> Children { get; set; } = new();
}

/// <summary>A scene, which belongs to exactly one room or zone via <see cref="Group"/>.</summary>
public sealed class HueSceneResource
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("metadata")] public HueMetadata Metadata { get; set; } = new();

    /// <summary>The room or zone this scene applies to. <c>rtype</c> is <c>room</c> or <c>zone</c>.</summary>
    [JsonPropertyName("group")] public HueResourceReference? Group { get; set; }

    [JsonPropertyName("status")] public HueSceneStatus? Status { get; set; }
}

/// <summary>Whether a scene is the one currently showing.</summary>
public sealed class HueSceneStatus
{
    /// <summary>Observed values include <c>inactive</c> and <c>static</c>; a dynamic recall reports
    /// differently again. Deliberately a string rather than an enum — it is only ever compared
    /// against <c>inactive</c>, and an unfamiliar value should read as "something is on" rather
    /// than crash a menu build.</summary>
    [JsonPropertyName("active")] public string? Active { get; set; }

    [JsonPropertyName("last_recall")] public DateTimeOffset? LastRecall { get; set; }
}

/// <summary>The bridge resource. Carries the immutable id HueBar pins certificates against.</summary>
public sealed class HueBridgeResource
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("bridge_id")] public string? BridgeId { get; set; }
    [JsonPropertyName("owner")] public HueResourceReference? Owner { get; set; }
}

/// <summary>A device, used only to read the bridge's own user-set name for the settings list.</summary>
public sealed class HueDevice
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("metadata")] public HueMetadata Metadata { get; set; } = new();
}

// ---------------------------------------------------------------------------
// CLIP v2 request bodies
// ---------------------------------------------------------------------------

/// <summary>Body of <c>PUT /clip/v2/resource/scene/&lt;id&gt;</c> to activate a scene.</summary>
public sealed class HueSceneRecall
{
    [JsonPropertyName("recall")] public HueRecall Recall { get; set; } = new();
}

/// <summary>
/// The activation instruction. <c>active</c> applies the scene as stored; the bridge then reports
/// <c>status.active: "static"</c>.
/// </summary>
public sealed class HueRecall
{
    [JsonPropertyName("action")] public string Action { get; set; } = "active";
}

/// <summary>Body of <c>PUT /clip/v2/resource/grouped_light/&lt;id&gt;</c> to switch an area.</summary>
public sealed class HueGroupedLightPut
{
    [JsonPropertyName("on")] public HueOnState On { get; set; } = new();
}

public sealed class HueOnState
{
    [JsonPropertyName("on")] public bool On { get; set; }
}

// ---------------------------------------------------------------------------
// Pairing
//
// Credentials are still minted at POST /api — Signify kept the old endpoint as the v2 onboarding
// route, and the key it returns becomes the hue-application-key header. So the request and
// response below are genuinely v1-shaped, and that is the bridge's design rather than something
// left behind here. Nothing else in this file speaks that dialect.
// ---------------------------------------------------------------------------

/// <summary>Body of <c>POST /api</c>: <c>{"devicetype":"huebar#windows"}</c>.</summary>
public sealed class HuePairRequest
{
    [JsonPropertyName("devicetype")] public string DeviceType { get; set; } = "";
}

/// <summary>One element of the array <c>POST /api</c> returns.</summary>
public sealed class HueApiResponse
{
    [JsonPropertyName("success")] public Dictionary<string, JsonElement>? Success { get; set; }
    [JsonPropertyName("error")] public HueError? Error { get; set; }
}

/// <summary>A pairing error. Type 101 is "link button not pressed", the one worth retrying.</summary>
public sealed class HueError
{
    [JsonPropertyName("type")] public int Type { get; set; }
    [JsonPropertyName("address")] public string? Address { get; set; }
    [JsonPropertyName("description")] public string? Description { get; set; }
}

/// <summary>Raised when the bridge reports an error where a result was expected.</summary>
public sealed class HueApiException : Exception
{
    public HueApiException(string message) : base(message)
    {
    }
}

/// <summary>
/// Result of a pairing attempt. <see cref="LinkButtonNotPressed"/> means "retry after pressing".
/// </summary>
public sealed class PairResult
{
    public bool Success { get; private init; }

    /// <summary>The key the bridge issued. Named for the wire field <c>POST /api</c> returns; once
    /// stored it is an application key, and everything downstream calls it that.</summary>
    public string? Username { get; private init; }

    public int ErrorType { get; private init; }
    public string? ErrorMessage { get; private init; }

    public bool LinkButtonNotPressed => ErrorType == 101;

    public static PairResult Ok(string username) => new() { Success = true, Username = username };
    public static PairResult Fail(int type, string message) => new() { Success = false, ErrorType = type, ErrorMessage = message };
}
