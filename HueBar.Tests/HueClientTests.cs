using System.Net;
using System.Text.Json;
using HueBar.Core;

namespace HueBar.Tests;

public class HueClientTests
{
    /// <summary>An empty CLIP v2 envelope, the shape every read answers with.</summary>
    private const string EmptyEnvelope = """{"errors":[],"data":[]}""";

    /// <summary>What v2 reports for an unauthorized key or a missing resource: a description, and
    /// no error code at all.</summary>
    private const string ErrorEnvelope =
        """{"errors":[{"description":"Not Found"}],"data":[]}""";

    // ---- DiscoverBridgesAsync -------------------------------------------------
    // Cloud discovery predates both APIs and is unchanged by v2.

    [Fact]
    public async Task Discover_parses_the_bridge_list_and_calls_the_cloud_endpoint()
    {
        var stub = StubHttpMessageHandler.AlwaysReturns(
            """[ { "id": "001788fffe123456", "internalipaddress": "192.168.0.14", "port": 443 } ]""");

        var bridges = await stub.NewUnauthenticatedClient().DiscoverBridgesAsync();

        var bridge = Assert.Single(bridges);
        Assert.Equal("001788fffe123456", bridge.Id);
        Assert.Equal("192.168.0.14", bridge.InternalIpAddress);
        Assert.Equal(443, bridge.Port);
        Assert.Equal("https://discovery.meethue.com/", stub.Requests.Single().Uri.ToString());
    }

    [Fact]
    public async Task Discover_returns_empty_on_network_failure()
    {
        Assert.Empty(await StubHttpMessageHandler.AlwaysThrows().NewUnauthenticatedClient().DiscoverBridgesAsync());
    }

    [Fact]
    public async Task Discover_returns_empty_when_body_is_json_null()
    {
        Assert.Empty(await StubHttpMessageHandler.AlwaysReturns("null").NewUnauthenticatedClient().DiscoverBridgesAsync());
    }

    // ---- PairAsync ------------------------------------------------------------
    // Credentials are still minted at POST /api; Signify kept that endpoint as the v2 onboarding
    // route, so this section stays v1-shaped on purpose.

    [Fact]
    public async Task Pair_returns_the_key_on_success()
    {
        var stub = StubHttpMessageHandler.AlwaysReturns("""[ { "success": { "username": "abc123KEY" } } ]""");

        var result = await stub.NewUnauthenticatedClient().PairAsync("10.0.0.5");

        Assert.True(result.Success);
        Assert.Equal("abc123KEY", result.Username);
        Assert.False(result.LinkButtonNotPressed);
    }

    [Fact]
    public async Task Pair_posts_the_devicetype_over_https()
    {
        var stub = StubHttpMessageHandler.AlwaysReturns("""[ { "success": { "username": "k" } } ]""");

        await stub.NewUnauthenticatedClient().PairAsync("10.0.0.5", appName: "huebar", deviceName: "windows");

        var req = stub.Requests.Single();
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal("https://10.0.0.5/api", req.Uri.ToString());
        using var doc = JsonDocument.Parse(req.Body);
        Assert.Equal("huebar#windows", doc.RootElement.GetProperty("devicetype").GetString());
    }

    [Fact]
    public async Task Pair_reports_link_button_not_pressed_on_error_type_101()
    {
        var stub = StubHttpMessageHandler.AlwaysReturns(
            """[ { "error": { "type": 101, "address": "", "description": "link button not pressed" } } ]""");

        var result = await stub.NewUnauthenticatedClient().PairAsync("10.0.0.5");

        Assert.False(result.Success);
        Assert.True(result.LinkButtonNotPressed);
        Assert.Equal(101, result.ErrorType);
        Assert.Equal("link button not pressed", result.ErrorMessage);
    }

    [Fact]
    public async Task Pair_surfaces_other_bridge_errors_without_flagging_link_button()
    {
        var stub = StubHttpMessageHandler.AlwaysReturns(
            """[ { "error": { "type": 7, "address": "/", "description": "invalid value" } } ]""");

        var result = await stub.NewUnauthenticatedClient().PairAsync("10.0.0.5");

        Assert.False(result.Success);
        Assert.False(result.LinkButtonNotPressed);
        Assert.Equal(7, result.ErrorType);
    }

    [Fact]
    public async Task Pair_returns_a_failure_for_an_unexpected_empty_response()
    {
        var result = await StubHttpMessageHandler.AlwaysReturns("[]")
            .NewUnauthenticatedClient().PairAsync("10.0.0.5");

        Assert.False(result.Success);
        Assert.Equal(-1, result.ErrorType);
    }

    // ---- The application key --------------------------------------------------

    [Fact]
    public async Task Every_v2_call_carries_the_application_key_as_a_header()
    {
        // The key left the URL in v2. A test that only checked the path would not notice it going
        // missing, and the bridge would answer with an unauthorized error nobody could explain.
        var stub = StubHttpMessageHandler.AlwaysReturns(EmptyEnvelope);

        await stub.NewClient(address: "10.0.0.5", applicationKey: "SECRET").GetRoomsAsync();

        var req = stub.Requests.Single();
        Assert.Equal("SECRET", req.ApplicationKey);
        Assert.DoesNotContain("SECRET", req.Uri.ToString());
    }

    // ---- Reads ----------------------------------------------------------------

    [Fact]
    public async Task GetRooms_parses_the_envelope_and_targets_the_room_resource()
    {
        const string body = """
        {"errors":[],"data":[
          {"id":"11111111-1111-1111-1111-111111111111","id_v1":"/groups/1",
           "children":[{"rid":"d1","rtype":"device"}],
           "services":[{"rid":"gl-1","rtype":"grouped_light"}],
           "metadata":{"name":"Lounge","archetype":"living_room"},"type":"room"}]}
        """;
        var stub = StubHttpMessageHandler.AlwaysReturns(body);

        var rooms = await stub.NewClient().GetRoomsAsync();

        var room = Assert.Single(rooms);
        Assert.Equal("11111111-1111-1111-1111-111111111111", room.Id);
        Assert.Equal("Lounge", room.Metadata.Name);
        Assert.Equal("living_room", room.Metadata.Archetype);
        Assert.Equal("gl-1", room.Services.Single(s => s.Rtype == "grouped_light").Rid);
        Assert.Equal("https://10.0.0.5/clip/v2/resource/room", stub.Requests.Single().Uri.ToString());
    }

    [Fact]
    public async Task GetZones_targets_the_zone_resource()
    {
        var stub = StubHttpMessageHandler.AlwaysReturns(EmptyEnvelope);

        await stub.NewClient().GetZonesAsync();

        Assert.Equal("https://10.0.0.5/clip/v2/resource/zone", stub.Requests.Single().Uri.ToString());
    }

    [Fact]
    public async Task GetScenes_parses_the_group_reference_and_targets_the_scene_resource()
    {
        const string body = """
        {"errors":[],"data":[
          {"id":"bbbbbbbb-1111-1111-1111-111111111111","metadata":{"name":"Relax"},
           "group":{"rid":"11111111-1111-1111-1111-111111111111","rtype":"room"},
           "status":{"active":"inactive"},"type":"scene"}]}
        """;
        var stub = StubHttpMessageHandler.AlwaysReturns(body);

        var scenes = await stub.NewClient().GetScenesAsync();

        var scene = Assert.Single(scenes);
        Assert.Equal("Relax", scene.Metadata.Name);
        Assert.Equal("11111111-1111-1111-1111-111111111111", scene.Group!.Rid);
        Assert.Equal("room", scene.Group.Rtype);
        Assert.Equal("inactive", scene.Status!.Active);
        Assert.Equal("https://10.0.0.5/clip/v2/resource/scene", stub.Requests.Single().Uri.ToString());
    }

    [Fact]
    public async Task A_read_throws_a_friendly_error_when_the_bridge_reports_one()
    {
        // v2 always answers with the same envelope, so failure arrives as a populated errors array
        // rather than as a differently shaped body. There is nothing to sniff for.
        var client = StubHttpMessageHandler.AlwaysReturns(ErrorEnvelope).NewClient();

        var ex = await Assert.ThrowsAsync<HueApiException>(() => client.GetRoomsAsync());
        Assert.Equal("Not Found", ex.Message);
    }

    [Fact]
    public async Task Every_read_surfaces_a_reported_error_rather_than_an_empty_result()
    {
        var client = StubHttpMessageHandler.AlwaysReturns(ErrorEnvelope).NewClient();

        await Assert.ThrowsAsync<HueApiException>(() => client.GetZonesAsync());
        await Assert.ThrowsAsync<HueApiException>(() => client.GetScenesAsync());
    }

    [Fact]
    public async Task A_read_that_fails_at_the_transport_with_no_reported_error_still_throws()
    {
        // An HTTP failure whose body carries no errors array: report the status rather than
        // pretending an empty result set.
        var client = StubHttpMessageHandler
            .AlwaysReturns(EmptyEnvelope, HttpStatusCode.InternalServerError)
            .NewClient();

        await Assert.ThrowsAsync<HueApiException>(() => client.GetRoomsAsync());
    }

    // ---- Bridge identity ------------------------------------------------------

    [Fact]
    public async Task GetBridgeId_reads_the_bridge_resource()
    {
        const string body = """
        {"errors":[],"data":[{"id":"ffff","bridge_id":"001788FFFE2A6682",
        "owner":{"rid":"dev-1","rtype":"device"},"type":"bridge"}]}
        """;
        var stub = StubHttpMessageHandler.AlwaysReturns(body);

        Assert.Equal("001788FFFE2A6682", await stub.NewClient().GetBridgeIdAsync());
        Assert.Equal("https://10.0.0.5/clip/v2/resource/bridge", stub.Requests.Single().Uri.ToString());
    }

    [Fact]
    public async Task GetBridgeId_returns_null_when_the_bridge_reports_an_error()
    {
        // Identifying a bridge is best-effort; it must never block adding one.
        Assert.Null(await StubHttpMessageHandler.AlwaysReturns(ErrorEnvelope).NewClient().GetBridgeIdAsync());
    }

    [Fact]
    public async Task GetBridgeId_returns_null_on_network_failure()
    {
        Assert.Null(await StubHttpMessageHandler.AlwaysThrows().NewClient().GetBridgeIdAsync());
    }

    [Fact]
    public async Task GetBridgeName_follows_the_owner_reference_to_the_device()
    {
        // Two hops: v2 separates a thing's identity from what the user called it. The name lives on
        // the device that owns the bridge service.
        var stub = StubHttpMessageHandler.Returns(
            """{"errors":[],"data":[{"id":"ffff","bridge_id":"001788FFFE2A6682","owner":{"rid":"dev-1","rtype":"device"},"type":"bridge"}]}""",
            """{"errors":[],"data":[{"id":"dev-1","metadata":{"name":"Hall Bridge"},"type":"device"}]}""");

        Assert.Equal("Hall Bridge", await stub.NewClient().GetBridgeNameAsync());
        Assert.Equal(
            new[] { "https://10.0.0.5/clip/v2/resource/bridge", "https://10.0.0.5/clip/v2/resource/device/dev-1" },
            stub.Requests.Select(r => r.Uri.ToString()));
    }

    [Fact]
    public async Task GetBridgeName_returns_null_when_the_bridge_has_no_owning_device()
    {
        var stub = StubHttpMessageHandler.AlwaysReturns(
            """{"errors":[],"data":[{"id":"ffff","bridge_id":"x","type":"bridge"}]}""");

        Assert.Null(await stub.NewClient().GetBridgeNameAsync());
    }

    [Fact]
    public async Task GetBridgeName_returns_null_on_network_failure()
    {
        Assert.Null(await StubHttpMessageHandler.AlwaysThrows().NewClient().GetBridgeNameAsync());
    }

    // ---- Writes ---------------------------------------------------------------

    private const string SceneWriteAck =
        """{"errors":[],"data":[{"rid":"bbbbbbbb-1111-1111-1111-111111111111","rtype":"scene"}]}""";

    [Fact]
    public async Task RecallScene_puts_the_recall_action_to_the_scene_itself()
    {
        // v1 put a scene id onto a group's action. v2 addresses the scene, which already knows its
        // area — so no area id appears anywhere in this call.
        var stub = StubHttpMessageHandler.AlwaysReturns(SceneWriteAck);

        bool ok = await stub.NewClient().RecallSceneAsync("bbbbbbbb-1111-1111-1111-111111111111");

        Assert.True(ok);
        var req = stub.Requests.Single();
        Assert.Equal(HttpMethod.Put, req.Method);
        Assert.Equal(
            "https://10.0.0.5/clip/v2/resource/scene/bbbbbbbb-1111-1111-1111-111111111111",
            req.Uri.ToString());
        using var doc = JsonDocument.Parse(req.Body);
        Assert.Equal("active", doc.RootElement.GetProperty("recall").GetProperty("action").GetString());
    }

    [Fact]
    public async Task TurnGroupedLightOff_puts_on_false_to_the_grouped_light_service()
    {
        var stub = StubHttpMessageHandler.AlwaysReturns(
            """{"errors":[],"data":[{"rid":"gl-1","rtype":"grouped_light"}]}""");

        bool ok = await stub.NewClient().TurnGroupedLightOffAsync("gl-1");

        Assert.True(ok);
        var req = stub.Requests.Single();
        Assert.Equal(HttpMethod.Put, req.Method);
        Assert.Equal("https://10.0.0.5/clip/v2/resource/grouped_light/gl-1", req.Uri.ToString());
        using var doc = JsonDocument.Parse(req.Body);
        Assert.False(doc.RootElement.GetProperty("on").GetProperty("on").GetBoolean());
    }

    [Fact]
    public async Task A_write_throws_when_the_bridge_reports_an_error()
    {
        var client = StubHttpMessageHandler.AlwaysReturns(ErrorEnvelope).NewClient();

        var ex = await Assert.ThrowsAsync<HueApiException>(() => client.RecallSceneAsync("s1"));
        Assert.Equal("Not Found", ex.Message);
    }

    [Fact]
    public async Task A_write_returns_false_when_the_bridge_acknowledges_nothing()
    {
        // HTTP 200, no errors, but an empty data array: the bridge did not say it touched anything.
        var client = StubHttpMessageHandler.AlwaysReturns(EmptyEnvelope).NewClient();

        Assert.False(await client.RecallSceneAsync("s1"));
    }

    [Fact]
    public async Task A_write_throws_on_a_non_success_status_with_no_reported_error()
    {
        var client = StubHttpMessageHandler
            .AlwaysReturns(EmptyEnvelope, HttpStatusCode.InternalServerError)
            .NewClient();

        await Assert.ThrowsAsync<HueApiException>(() => client.TurnGroupedLightOffAsync("gl-1"));
    }
}
