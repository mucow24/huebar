using System.Text.Json;
using HueBar.Core;

namespace HueBar.Tests;

/// <summary>
/// Pins the <c>[JsonPropertyName]</c> wiring against the real (lower-cased, oddly-named)
/// shapes the Hue v1 bridge actually returns. If someone renames a property or drops an
/// attribute, these fail rather than silently deserializing to nulls at runtime.
///
/// Everything here goes through <see cref="HueJsonContext"/> rather than reflection-based
/// <c>JsonSerializer</c>, because the context is what the app actually uses — a test that
/// reflected instead would still pass after a change that breaks the trimmed build.
/// </summary>
public class ModelSerializationTests
{
    [Fact]
    public void DiscoveredBridge_maps_internalipaddress()
    {
        var bridges = JsonSerializer.Deserialize(
            """[ { "id": "abc", "internalipaddress": "192.168.0.14", "port": 443 } ]""",
            HueJsonContext.Default.ListDiscoveredBridge)!;

        Assert.Equal("192.168.0.14", bridges[0].InternalIpAddress);
        Assert.Equal("abc", bridges[0].Id);
        Assert.Equal(443, bridges[0].Port);
    }

    [Fact]
    public void HueGroup_maps_name_type_class_and_lights()
    {
        var group = JsonSerializer.Deserialize(
            """{ "name": "Lounge", "type": "Room", "class": "Lounge", "lights": ["9","1","2"] }""",
            HueJsonContext.Default.HueGroup)!;

        Assert.Equal("Lounge", group.Name);
        Assert.Equal("Room", group.Type);
        Assert.Equal("Lounge", group.Class);
        Assert.Equal(new[] { "9", "1", "2" }, group.Lights);
    }

    [Fact]
    public void HueScene_maps_name_type_group_and_lights()
    {
        var scene = JsonSerializer.Deserialize(
            """{ "name": "Nightlight", "type": "GroupScene", "group": "1", "lights": ["2"] }""",
            HueJsonContext.Default.HueScene)!;

        Assert.Equal("Nightlight", scene.Name);
        Assert.Equal("GroupScene", scene.Type);
        Assert.Equal("1", scene.Group);
        Assert.Equal(new[] { "2" }, scene.Lights);
    }

    [Fact]
    public void HueApiResponse_maps_the_link_button_error()
    {
        var responses = JsonSerializer.Deserialize(
            """[ { "error": { "type": 101, "address": "/", "description": "link button not pressed" } } ]""",
            HueJsonContext.Default.ListHueApiResponse)!;

        Assert.Null(responses[0].Success);
        Assert.NotNull(responses[0].Error);
        Assert.Equal(101, responses[0].Error!.Type);
        Assert.Equal("link button not pressed", responses[0].Error!.Description);
    }

    [Fact]
    public void HueApiResponse_maps_the_success_element()
    {
        var responses = JsonSerializer.Deserialize(
            """[ { "success": { "username": "newkey" } } ]""",
            HueJsonContext.Default.ListHueApiResponse)!;

        Assert.Null(responses[0].Error);
        Assert.NotNull(responses[0].Success);
        Assert.Equal("newkey", responses[0].Success!["username"].GetString());
    }

    [Fact]
    public void BridgeConfig_maps_name_and_bridgeid_and_ignores_the_rest()
    {
        var config = JsonSerializer.Deserialize(
            """{ "name": "Living room", "bridgeid": "001788FFFE123456", "swversion": "1962097030" }""",
            HueJsonContext.Default.BridgeConfig)!;

        Assert.Equal("Living room", config.Name);
        Assert.Equal("001788FFFE123456", config.BridgeId);
    }

    // ---- Request shapes -------------------------------------------------------
    // These were anonymous types before source generation. The bridge is strict about what it
    // accepts, so the emitted JSON is pinned exactly rather than just spot-checked.

    [Fact]
    public void HuePairRequest_serializes_to_the_lower_cased_devicetype_key()
    {
        var json = JsonSerializer.Serialize(
            new HuePairRequest { DeviceType = "huebar#windows" },
            HueJsonContext.Default.HuePairRequest);

        Assert.Equal("""{"devicetype":"huebar#windows"}""", json);
    }

    /// <summary>
    /// The action object carries both a scene and an on field, but the bridge expects exactly one
    /// key per call. If <c>WhenWritingNull</c> is ever lost from the context, the unset half starts
    /// appearing as an explicit null and these fail.
    /// </summary>
    [Fact]
    public void HueGroupAction_writes_only_the_scene_key_when_recalling_a_scene()
    {
        var json = JsonSerializer.Serialize(
            new HueGroupAction { Scene = "sX" },
            HueJsonContext.Default.HueGroupAction);

        Assert.Equal("""{"scene":"sX"}""", json);
    }

    [Fact]
    public void HueGroupAction_writes_only_the_on_key_when_turning_a_group_off()
    {
        var json = JsonSerializer.Serialize(
            new HueGroupAction { On = false },
            HueJsonContext.Default.HueGroupAction);

        Assert.Equal("""{"on":false}""", json);
    }

    /// <summary>
    /// End-to-end guard: bridge JSON → models → mapper, so the property attributes and the
    /// dictionary keying are proven to line up with what <see cref="RoomSceneMapper"/> reads.
    /// </summary>
    [Fact]
    public void Real_bridge_json_flows_through_models_into_the_mapper()
    {
        const string groupsJson = """
        {
          "1": { "name": "Lounge", "lights": ["9","1","2"], "type": "Room", "class": "Lounge" },
          "3": { "name": "Downstairs", "lights": ["9","1"], "type": "Zone", "class": "Other" },
          "7": { "name": "Ad hoc", "lights": ["5"], "type": "LightGroup" }
        }
        """;
        const string scenesJson = """
        {
          "8AuCtLbIiEJJRNB": { "name": "Nightlight", "type": "GroupScene", "group": "1" },
          "abc": { "name": "Energize", "type": "GroupScene", "group": "1" },
          "def": { "name": "Zone Chill", "type": "GroupScene", "group": "3" },
          "ghi": { "name": "Legacy", "type": "LightScene", "lights": ["1"] }
        }
        """;

        var groups = JsonSerializer.Deserialize(groupsJson, HueJsonContext.Default.DictionaryStringHueGroup)!;
        var scenes = JsonSerializer.Deserialize(scenesJson, HueJsonContext.Default.DictionaryStringHueScene)!;

        var rooms = RoomSceneMapper.BuildRooms(groups, scenes, includeZones: true);

        var lounge = rooms.Single(r => r.Name == "Lounge");
        Assert.Equal(new[] { "Energize", "Nightlight" }, lounge.Scenes.Select(s => s.Name));
        Assert.Equal(new[] { "Zone Chill" }, rooms.Single(r => r.Name == "Downstairs").Scenes.Select(s => s.Name));
        Assert.DoesNotContain(rooms, r => r.Name == "Ad hoc");
    }
}
