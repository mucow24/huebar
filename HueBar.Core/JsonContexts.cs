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
/// <c>WhenWritingNull</c> matters for <see cref="HueGroupAction"/>: the bridge expects a
/// single-key object, and this is what keeps the unset half out of the payload.
/// </summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(List<DiscoveredBridge>))]
[JsonSerializable(typeof(List<HueApiResponse>))]
[JsonSerializable(typeof(BridgeConfig))]
[JsonSerializable(typeof(Dictionary<string, HueGroup>))]
[JsonSerializable(typeof(Dictionary<string, HueScene>))]
[JsonSerializable(typeof(HuePairRequest))]
[JsonSerializable(typeof(HueGroupAction))]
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
