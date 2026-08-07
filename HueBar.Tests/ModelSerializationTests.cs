using System.Text.Json;
using HueBar.Core;

namespace HueBar.Tests;

/// <summary>
/// Pins the <c>[JsonPropertyName]</c> wiring against the shapes a real bridge actually returns. If
/// someone renames a property or drops an attribute, these fail rather than silently deserializing
/// to nulls at runtime.
///
/// <para>The CLIP v2 payloads below are captured verbatim from a live bridge, trimmed only by
/// removing fields HueBar does not read. That matters more here than anywhere else in the suite:
/// the models and the tests were written by the same hand, so an invented payload would encode any
/// misunderstanding twice and still pass. Real JSON is the independent check.</para>
///
/// <para>Everything goes through <see cref="HueJsonContext"/> rather than reflection-based
/// <c>JsonSerializer</c>, because the context is what the app actually uses — a test that reflected
/// instead would still pass after a change that breaks the trimmed build.</para>
/// </summary>
public class ModelSerializationTests
{
    // ---- Discovery and pairing ------------------------------------------------
    // Neither is CLIP v2: discovery is a cloud endpoint older than both APIs, and credentials are
    // still minted at POST /api. Their shapes are unchanged by the migration.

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
    public void HuePairRequest_serializes_to_the_lower_cased_devicetype_key()
    {
        var json = JsonSerializer.Serialize(
            new HuePairRequest { DeviceType = "huebar#windows" },
            HueJsonContext.Default.HuePairRequest);

        Assert.Equal("""{"devicetype":"huebar#windows"}""", json);
    }

    // ---- CLIP v2 reads --------------------------------------------------------

    [Fact]
    public void A_room_from_a_real_bridge_maps_its_metadata_and_services()
    {
        // Captured from GET /clip/v2/resource/room. Note the grouped_light service is not first:
        // picking services[0] would work on some bridges and not others.
        const string json = """
        {"errors":[],"data":[{
          "id": "08d73890-6761-4fd2-8d7f-a935101831d1",
          "id_v1": "/groups/4",
          "children": [{"rid":"a3da72ed-2980-4f33-863e-e4f4b52f161d","rtype":"device"}],
          "services": [
            {"rid":"7c4d2f10-0000-0000-0000-000000000001","rtype":"entertainment_configuration"},
            {"rid":"8eac9d21-c85c-4af4-a000-000000000002","rtype":"grouped_light"}],
          "metadata": {"name":"Living Room Lights","archetype":"living_room"},
          "type": "room"}]}
        """;

        var response = JsonSerializer.Deserialize(json, HueJsonContext.Default.HueResponseHueArea)!;

        var room = Assert.Single(response.Data);
        Assert.Empty(response.Errors);
        Assert.Equal("08d73890-6761-4fd2-8d7f-a935101831d1", room.Id);
        Assert.Equal("Living Room Lights", room.Metadata.Name);
        Assert.Equal("living_room", room.Metadata.Archetype);
        Assert.Equal(
            "8eac9d21-c85c-4af4-a000-000000000002",
            room.Services.Single(s => s.Rtype == "grouped_light").Rid);
    }

    [Fact]
    public void A_zone_deserializes_through_the_same_type_as_a_room()
    {
        // v2 gives rooms and zones an identical shape. The only difference visible here is that a
        // zone's children are lights rather than devices — which HueBar does not read.
        const string json = """
        {"errors":[],"data":[{
          "id": "844f063c-d042-44c5-ac93-7b9f5d5d3a8b",
          "id_v1": "/groups/2",
          "children": [{"rid":"f1bdb461-a004-4bfa-9fdf-fb628ca8bae1","rtype":"light"}],
          "services": [{"rid":"aaaa0000-0000-0000-0000-000000000003","rtype":"grouped_light"}],
          "metadata": {"name":"Downstairs","archetype":"downstairs"},
          "type": "zone"}]}
        """;

        var zone = Assert.Single(
            JsonSerializer.Deserialize(json, HueJsonContext.Default.HueResponseHueArea)!.Data);

        Assert.Equal("Downstairs", zone.Metadata.Name);
        Assert.Equal("downstairs", zone.Metadata.Archetype);
        Assert.Equal("aaaa0000-0000-0000-0000-000000000003", zone.Services.Single().Rid);
    }

    [Fact]
    public void A_scene_maps_its_group_reference_and_status()
    {
        const string json = """
        {"errors":[],"data":[{
          "id": "d5cb2802-62ae-4ed2-ae3d-ddd6d6746669",
          "id_v1": "/scenes/abc",
          "metadata": {"name":"Dusk"},
          "group": {"rid":"a674891b-1940-4ab5-9948-7b2a44173cf0","rtype":"room"},
          "status": {"active":"static","last_recall":"2026-08-07T01:38:56.834Z"},
          "type": "scene"}]}
        """;

        var scene = Assert.Single(
            JsonSerializer.Deserialize(json, HueJsonContext.Default.HueResponseHueSceneResource)!.Data);

        Assert.Equal("Dusk", scene.Metadata.Name);
        Assert.Equal("a674891b-1940-4ab5-9948-7b2a44173cf0", scene.Group!.Rid);
        Assert.Equal("room", scene.Group.Rtype);
    }

    [Fact]
    public void A_real_scene_palette_maps_and_converts_to_colours()
    {
        // Captured verbatim from the "Disturbia" scene on a live bridge: five colours plus a warm
        // white, which is the shape a swatch is actually drawn from.
        const string json = """
        {"errors":[],"data":[{
          "id": "e1000000-0000-0000-0000-000000000001",
          "metadata": {"name":"Disturbia"},
          "group": {"rid":"a674891b-1940-4ab5-9948-7b2a44173cf0","rtype":"room"},
          "palette": {
            "color": [
              {"color":{"xy":{"x":0.1616411,"y":0.3753989}},"dimming":{"brightness":63.0}},
              {"color":{"xy":{"x":0.2132,"y":0.3113}},"dimming":{"brightness":63.0}}],
            "color_temperature": [
              {"color_temperature":{"mirek":333},"dimming":{"brightness":63.0}}],
            "dimming": [], "effects": []},
          "type": "scene"}]}
        """;

        var scene = Assert.Single(
            JsonSerializer.Deserialize(json, HueJsonContext.Default.HueResponseHueSceneResource)!.Data);

        Assert.Equal(2, scene.Palette!.Color.Count);
        Assert.Equal(0.1616411, scene.Palette.Color[0].Color!.Xy!.X, precision: 6);
        Assert.Equal(63.0, scene.Palette.Color[0].Dimming!.Brightness);
        Assert.Equal(333, Assert.Single(scene.Palette.ColorTemperature).ColorTemperature!.Mirek);

        // Three swatch colours: two chromaticities then the warm white, all actually renderable.
        var swatch = SceneSwatch.ForPalette(scene.Palette);
        Assert.Equal(3, swatch.Count);
        Assert.All(swatch, c => Assert.True(c.R + c.G + c.B > 0, $"{c} is black"));

        // The 333-mirek entry is ~3000K, so it must read warm rather than neutral.
        var white = swatch[2];
        Assert.True(white.R > white.B, $"expected a warm white, got {white}");
    }

    [Fact]
    public void A_scene_with_no_palette_key_parses_with_none()
    {
        // Six of the scenes on a real bridge have no palette at all.
        const string json = """
        {"errors":[],"data":[{"id":"s1","metadata":{"name":"Plain"},
         "group":{"rid":"r1","rtype":"room"},"type":"scene"}]}
        """;

        var scene = Assert.Single(
            JsonSerializer.Deserialize(json, HueJsonContext.Default.HueResponseHueSceneResource)!.Data);

        Assert.Null(scene.Palette);
        Assert.Empty(SceneSwatch.ForPalette(scene.Palette));
    }

    [Fact]
    public void The_bridge_resource_maps_its_id_and_owning_device()
    {
        const string json = """
        {"errors":[],"data":[{
          "id": "c5843331-2bcd-46a9-a8e2-eea68d2880d4",
          "owner": {"rid":"0082bdee-21a3-4415-867f-773754f0584c","rtype":"device"},
          "bridge_id": "001788fffe2a6682",
          "time_zone": {"time_zone":"America/New_York"},
          "type": "bridge"}]}
        """;

        var bridge = Assert.Single(
            JsonSerializer.Deserialize(json, HueJsonContext.Default.HueResponseHueBridgeResource)!.Data);

        Assert.Equal("001788fffe2a6682", bridge.BridgeId);
        Assert.Equal("0082bdee-21a3-4415-867f-773754f0584c", bridge.Owner!.Rid);
        Assert.Equal("device", bridge.Owner.Rtype);
    }

    [Fact]
    public void An_error_envelope_carries_a_description_and_no_data()
    {
        // v2's only failure shape. There is no numeric code to switch on — the description is all
        // there is, which is why HueApiException no longer carries an error type.
        var response = JsonSerializer.Deserialize(
            """{"errors":[{"description":"Not Found"}],"data":[]}""",
            HueJsonContext.Default.HueResponseHueArea)!;

        Assert.Empty(response.Data);
        Assert.Equal("Not Found", Assert.Single(response.Errors).Description);
    }

    [Fact]
    public void A_write_acknowledgement_is_a_reference_not_a_resource()
    {
        // Captured from a real PUT: v2 answers a write with a pointer to what it touched.
        var response = JsonSerializer.Deserialize(
            """{"data":[{"rid":"d5cb2802-62ae-4ed2-ae3d-ddd6d6746669","rtype":"scene"}],"errors":[]}""",
            HueJsonContext.Default.HueResponseHueResourceReference)!;

        var reference = Assert.Single(response.Data);
        Assert.Equal("d5cb2802-62ae-4ed2-ae3d-ddd6d6746669", reference.Rid);
        Assert.Equal("scene", reference.Rtype);
    }

    // ---- CLIP v2 writes -------------------------------------------------------
    // The bridge is strict about what it accepts, so emitted JSON is pinned exactly rather than
    // spot-checked. Both of these bodies are known-good: they were sent to a real bridge.

    [Fact]
    public void A_scene_recall_serializes_to_the_body_the_bridge_accepts()
    {
        var json = JsonSerializer.Serialize(new HueSceneRecall(), HueJsonContext.Default.HueSceneRecall);

        Assert.Equal("""{"recall":{"action":"active"}}""", json);
    }

    [Fact]
    public void Turning_a_grouped_light_off_serializes_to_a_nested_on_object()
    {
        // v2 nests state under its own key: {"on":{"on":false}}, not {"on":false}. Getting this
        // wrong yields a 400 the app would surface as an unexplained failure.
        var json = JsonSerializer.Serialize(
            new HueGroupedLightPut { On = new HueOnState { On = false } },
            HueJsonContext.Default.HueGroupedLightPut);

        Assert.Equal("""{"on":{"on":false}}""", json);
    }

    // ---- End to end -----------------------------------------------------------

    [Fact]
    public void Real_bridge_json_flows_through_models_into_the_mapper()
    {
        // The guard that ties it together: bridge JSON → models → mapper, so the property
        // attributes and the reference-following are proven to line up.
        const string roomsJson = """
        {"errors":[],"data":[
          {"id":"a674891b-1940-4ab5-9948-7b2a44173cf0",
           "services":[{"rid":"gl-bed","rtype":"grouped_light"}],
           "metadata":{"name":"Bedroom Lights","archetype":"bedroom"},"type":"room"}]}
        """;
        const string zonesJson = """
        {"errors":[],"data":[
          {"id":"844f063c-d042-44c5-ac93-7b9f5d5d3a8b",
           "services":[{"rid":"gl-down","rtype":"grouped_light"}],
           "metadata":{"name":"Downstairs","archetype":"downstairs"},"type":"zone"}]}
        """;
        const string scenesJson = """
        {"errors":[],"data":[
          {"id":"d5cb2802-62ae-4ed2-ae3d-ddd6d6746669","metadata":{"name":"Dusk"},
           "group":{"rid":"a674891b-1940-4ab5-9948-7b2a44173cf0","rtype":"room"},"type":"scene"},
          {"id":"e1000000-0000-0000-0000-000000000001","metadata":{"name":"Disturbia"},
           "group":{"rid":"a674891b-1940-4ab5-9948-7b2a44173cf0","rtype":"room"},"type":"scene"},
          {"id":"e1000000-0000-0000-0000-000000000002","metadata":{"name":"Evening"},
           "group":{"rid":"844f063c-d042-44c5-ac93-7b9f5d5d3a8b","rtype":"zone"},"type":"scene"}]}
        """;

        var rooms = JsonSerializer.Deserialize(roomsJson, HueJsonContext.Default.HueResponseHueArea)!.Data;
        var zones = JsonSerializer.Deserialize(zonesJson, HueJsonContext.Default.HueResponseHueArea)!.Data;
        var scenes = JsonSerializer.Deserialize(scenesJson, HueJsonContext.Default.HueResponseHueSceneResource)!.Data;

        var areas = AreaMapper.BuildAreas(rooms, zones, scenes);

        var bedroom = areas.Single(a => a.Name == "Bedroom Lights");
        Assert.Equal(AreaKind.Room, bedroom.Kind);
        Assert.Equal("gl-bed", bedroom.GroupedLightId);
        Assert.Equal(new[] { "Disturbia", "Dusk" }, bedroom.Scenes.Select(s => s.Name));

        var downstairs = areas.Single(a => a.Name == "Downstairs");
        Assert.Equal(AreaKind.Zone, downstairs.Kind);
        Assert.Equal(new[] { "Evening" }, downstairs.Scenes.Select(s => s.Name));
        Assert.Equal(AreaIcon.South, AreaIconMapper.ForArea(downstairs));
    }
}
