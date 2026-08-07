using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace HueBar.Core;

/// <summary>
/// Thin async client for the Philips Hue local API v1 (CLIP over HTTPS). All calls are best-effort
/// and surface failures as exceptions or typed results.
///
/// <para>The transport is supplied rather than built here, because a bridge's certificate can only
/// be judged against the bridge id expected at that address — see <see cref="BridgeHttp"/>.</para>
/// </summary>
public sealed class HueClient
{
    private readonly HttpClient _http;

    /// <summary>
    /// The production constructor: builds a client that validates bridge certificates against
    /// Signify's roots, consulting <paramref name="registry"/> for which bridge is expected where.
    /// </summary>
    public HueClient(BridgeTrustRegistry registry)
        : this(BridgeHttp.CreateClient(registry))
    {
    }

    /// <summary>
    /// Takes an already-configured client. Tests use this to substitute the transport.
    /// </summary>
    /// <remarks>
    /// There is deliberately no parameterless overload. One would have to invent an
    /// <see cref="HttpClient"/>, and the only one available to invent is a bare one with no
    /// certificate validation attached — which works perfectly against a real bridge while checking
    /// nothing at all. Requiring the caller to supply either a registry or a client makes that
    /// mistake a compile error instead of a silent downgrade.
    /// </remarks>
    public HueClient(HttpClient http)
    {
        _http = http;
    }

    /// <summary>Cloud discovery. Returns an empty list on any failure (network, rate-limit, none found).</summary>
    public async Task<List<DiscoveredBridge>> DiscoverBridgesAsync(CancellationToken ct = default)
    {
        try
        {
            var body = await _http.GetStringAsync("https://discovery.meethue.com/", ct);
            return JsonSerializer.Deserialize(body, HueJsonContext.Default.ListDiscoveredBridge) ?? new();
        }
        catch
        {
            return new();
        }
    }

    /// <summary>
    /// Attempts to create an application key. The physical link button on the bridge must be
    /// pressed within ~30s beforehand; otherwise the bridge replies with error type 101 and
    /// <see cref="PairResult.LinkButtonNotPressed"/> is true (caller should retry).
    /// </summary>
    public async Task<PairResult> PairAsync(string bridgeIp, string appName = "huebar", string deviceName = "windows", CancellationToken ct = default)
    {
        var url = $"https://{bridgeIp}/api";
        var payload = JsonSerializer.Serialize(
            new HuePairRequest { DeviceType = $"{appName}#{deviceName}" },
            HueJsonContext.Default.HuePairRequest);
        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var resp = await _http.PostAsync(url, content, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        var items = JsonSerializer.Deserialize(body, HueJsonContext.Default.ListHueApiResponse);
        var first = items is { Count: > 0 } ? items[0] : null;

        if (first?.Success is { } success && success.TryGetValue("username", out var u))
            return PairResult.Ok(u.GetString() ?? "");
        if (first?.Error is { } error)
            return PairResult.Fail(error.Type, error.Description ?? "Unknown bridge error.");
        return PairResult.Fail(-1, "Unexpected response from bridge.");
    }

    /// <summary>
    /// Best-effort fetch of the bridge's name and id from <c>GET /api/&lt;key&gt;/config</c>, used
    /// to label and identify a freshly paired bridge. Returns null on any failure (a network error,
    /// or the bridge returning an error array for a bad key) — enriching a bridge with a friendly
    /// name must never block adding it.
    /// </summary>
    public async Task<BridgeConfig?> GetBridgeConfigAsync(string bridgeIp, string username, CancellationToken ct = default)
    {
        try
        {
            var body = await _http.GetStringAsync($"https://{bridgeIp}/api/{username}/config", ct);
            // A bad key makes the bridge return an error *array*; there is no config object to read.
            if (body.TrimStart().StartsWith('['))
                return null;
            return JsonSerializer.Deserialize(body, HueJsonContext.Default.BridgeConfig);
        }
        catch
        {
            return null;
        }
    }

    public async Task<Dictionary<string, HueGroup>> GetGroupsAsync(string bridgeIp, string username, CancellationToken ct = default)
    {
        var body = await _http.GetStringAsync($"https://{bridgeIp}/api/{username}/groups", ct);
        return ParseObjectOrThrow(body, HueJsonContext.Default.DictionaryStringHueGroup);
    }

    public async Task<Dictionary<string, HueScene>> GetScenesAsync(string bridgeIp, string username, CancellationToken ct = default)
    {
        var body = await _http.GetStringAsync($"https://{bridgeIp}/api/{username}/scenes", ct);
        return ParseObjectOrThrow(body, HueJsonContext.Default.DictionaryStringHueScene);
    }

    /// <summary>Recalls a scene onto a group. Returns true when the bridge acknowledges success.</summary>
    public Task<bool> ActivateSceneAsync(string bridgeIp, string username, string groupId, string sceneId, CancellationToken ct = default)
        => SendGroupActionAsync(bridgeIp, username, groupId, new HueGroupAction { Scene = sceneId }, ct);

    /// <summary>Turns every light in a group (room/zone) off. Returns true on success.</summary>
    public Task<bool> TurnGroupOffAsync(string bridgeIp, string username, string groupId, CancellationToken ct = default)
        => SendGroupActionAsync(bridgeIp, username, groupId, new HueGroupAction { On = false }, ct);

    /// <summary>
    /// PUTs an action object to /groups/&lt;id&gt;/action (e.g. {"scene":"..."} or {"on":false}).
    /// Throws <see cref="HueApiException"/> if the bridge returns an error element.
    /// </summary>
    private async Task<bool> SendGroupActionAsync(string bridgeIp, string username, string groupId, HueGroupAction action, CancellationToken ct)
    {
        var url = $"https://{bridgeIp}/api/{username}/groups/{groupId}/action";
        var payload = JsonSerializer.Serialize(action, HueJsonContext.Default.HueGroupAction);
        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var resp = await _http.PutAsync(url, content, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        // Success shape: [{"success":{"/groups/<id>/action/<key>":<value>}}]
        var items = JsonSerializer.Deserialize(body, HueJsonContext.Default.ListHueApiResponse);
        var first = items is { Count: > 0 } ? items[0] : null;
        if (first?.Error is { } error)
            throw new HueApiException(error.Type, error.Description ?? "Bridge rejected the command.");
        return resp.IsSuccessStatusCode && first?.Success is not null;
    }

    /// <summary>
    /// Deserializes a JSON object payload. If the bridge instead returned an error array
    /// (e.g. "unauthorized user"), throws a <see cref="HueApiException"/> rather than a raw
    /// JSON exception, so callers can show a friendly message.
    /// </summary>
    private static T ParseObjectOrThrow<T>(string body, JsonTypeInfo<T> typeInfo)
    {
        if (body.TrimStart().StartsWith('['))
        {
            var errors = JsonSerializer.Deserialize(body, HueJsonContext.Default.ListHueApiResponse);
            var error = errors is { Count: > 0 } ? errors[0].Error : null;
            throw new HueApiException(error?.Type ?? -1, error?.Description ?? "Bridge returned an error.");
        }
        return JsonSerializer.Deserialize(body, typeInfo) ?? throw new HueApiException(-1, "Empty response from bridge.");
    }
}
