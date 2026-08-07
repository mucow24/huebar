using System.Text.Json.Serialization;

namespace HueBar.Core;

/// <summary>
/// Source-generated serialization for everything HueBar puts on, or reads off, the wire to a
/// bridge.
///
/// Reflection-based <c>JsonSerializer</c> cannot survive trimming: the trimmer has no way to see
/// that a model's properties are only ever touched through reflection, so it removes them and
/// deserialization quietly yields objects with null/default fields. That failure is invisible at
/// build time and total at runtime. Routing every call through a <see cref="JsonSerializerContext"/>
/// makes the shapes statically known, which is what lets the app be published trimmed.
///
/// Every CLIP v2 read is declared as its <see cref="HueResponse{T}"/> envelope rather than as a
/// bare resource, because that envelope is what the bridge actually returns — the errors array
/// arrives in the same body as the data and is read from the same deserialization.
/// </summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
// Discovery and pairing: not v2, and not shaped like it.
[JsonSerializable(typeof(List<DiscoveredBridge>))]
[JsonSerializable(typeof(List<HueApiResponse>))]
[JsonSerializable(typeof(HuePairRequest))]
// CLIP v2 reads.
[JsonSerializable(typeof(HueResponse<HueArea>))]
[JsonSerializable(typeof(HueResponse<HueSceneResource>))]
[JsonSerializable(typeof(HueResponse<HueBridgeResource>))]
[JsonSerializable(typeof(HueResponse<HueDevice>))]
[JsonSerializable(typeof(HueResponse<HueResourceReference>))]
// CLIP v2 writes.
[JsonSerializable(typeof(HueSceneRecall))]
[JsonSerializable(typeof(HueGroupedLightPut))]
public sealed partial class HueJsonContext : JsonSerializerContext
{
}

/// <summary>
/// Source-generated serialization for the on-disk settings file.
///
/// Kept separate from <see cref="HueJsonContext"/> because the options differ: settings.json is
/// written indented for humans, bridge payloads are not. The options that used to live in a
/// <c>JsonSerializerOptions</c> field on <see cref="AppSettings"/> are declared here instead —
/// source generation bakes them into the context, so there is exactly one place they can drift.
///
/// No naming policy is set, deliberately: existing settings.json files use the property names
/// verbatim (<c>Bridges</c>, <c>ActiveBridgeId</c>, and the legacy <c>BridgeIp</c>/<c>Username</c>),
/// and a camelCase policy here would silently stop reading every file already on disk.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AppSettings))]
public sealed partial class AppSettingsJsonContext : JsonSerializerContext
{
}
