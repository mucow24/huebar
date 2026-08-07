using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace HueBar.Core;

/// <summary>
/// Thin async client for the Philips Hue local API v2 (CLIP over HTTPS).
///
/// <para>The transport is supplied rather than built here, because a bridge's certificate can only
/// be judged against the bridge id expected at that address — see <see cref="BridgeHttp"/>.</para>
///
/// <para>The application key travels in a header, not the path, so it is state on the client rather
/// than a parameter on every call. Pairing is the exception and takes an address directly: it runs
/// before any key exists, which is the whole point of it.</para>
/// </summary>
public sealed class HueClient
{
    private readonly HttpClient _http;

    /// <summary>Address of the bridge this client talks to. Host, or host:port.</summary>
    public string Address { get; }

    /// <summary>
    /// A client bound to one bridge and one application key.
    /// </summary>
    public HueClient(HttpClient http, string address, string applicationKey)
    {
        _http = http;
        Address = address;
        ApplicationKey = applicationKey;
    }

    private string ApplicationKey { get; }

    /// <summary>
    /// A client with no credentials, for the two operations that precede having any: cloud
    /// discovery and pairing.
    /// </summary>
    public static HueClient Unauthenticated(HttpClient http) => new(http, address: "", applicationKey: "");

    private const string BaseResourcePath = "/clip/v2/resource";

    // ---- Discovery and pairing ------------------------------------------------
    // Neither of these speaks v2. Discovery is a cloud endpoint that predates both APIs, and
    // credentials are still minted at POST /api because Signify kept that as the v2 onboarding
    // route. Everything below this section is CLIP v2.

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
    public async Task<PairResult> PairAsync(string address, string appName = "huebar", string deviceName = "windows", CancellationToken ct = default)
    {
        var payload = JsonSerializer.Serialize(
            new HuePairRequest { DeviceType = $"{appName}#{deviceName}" },
            HueJsonContext.Default.HuePairRequest);
        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var resp = await _http.PostAsync($"https://{address}/api", content, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        var items = JsonSerializer.Deserialize(body, HueJsonContext.Default.ListHueApiResponse);
        var first = items is { Count: > 0 } ? items[0] : null;

        if (first?.Success is { } success && success.TryGetValue("username", out var u))
            return PairResult.Ok(u.GetString() ?? "");
        if (first?.Error is { } error)
            return PairResult.Fail(error.Type, error.Description ?? "Unknown bridge error.");
        return PairResult.Fail(-1, "Unexpected response from bridge.");
    }

    // ---- CLIP v2 --------------------------------------------------------------

    /// <summary>
    /// Asks the bridge who it is: its immutable id, and the name its owner gave it.
    ///
    /// <para>Both in one call because they take two hops that share a first step — the bridge
    /// resource carries the id and names the device that owns it, and the friendly name lives on
    /// that device. Fetching them separately would read the bridge resource twice.</para>
    ///
    /// <para>Best-effort throughout: a bridge that will not answer still gets added, keyed by
    /// whatever the certificate proved, so a naming hiccup never blocks pairing.</para>
    /// </summary>
    public async Task<BridgeDescription> DescribeBridgeAsync(CancellationToken ct = default)
    {
        try
        {
            var bridges = await GetAsync(HueJsonContext.Default.HueResponseHueBridgeResource, "bridge", ct);
            if (bridges.FirstOrDefault() is not { } bridge)
                return new BridgeDescription(null, null);

            if (bridge.Owner is not { Rtype: "device" } owner)
                return new BridgeDescription(bridge.BridgeId, null);

            var devices = await GetAsync(HueJsonContext.Default.HueResponseHueDevice, $"device/{owner.Rid}", ct);
            var name = devices.FirstOrDefault()?.Metadata.Name;
            return new BridgeDescription(
                bridge.BridgeId,
                string.IsNullOrWhiteSpace(name) ? null : name);
        }
        catch
        {
            return new BridgeDescription(null, null);
        }
    }

    public Task<List<HueArea>> GetRoomsAsync(CancellationToken ct = default) =>
        GetAsync(HueJsonContext.Default.HueResponseHueArea, "room", ct);

    public Task<List<HueArea>> GetZonesAsync(CancellationToken ct = default) =>
        GetAsync(HueJsonContext.Default.HueResponseHueArea, "zone", ct);

    public Task<List<HueSceneResource>> GetScenesAsync(CancellationToken ct = default) =>
        GetAsync(HueJsonContext.Default.HueResponseHueSceneResource, "scene", ct);

    /// <summary>
    /// Activates a scene. In v2 the scene is the thing addressed — it already knows its area and
    /// its per-light settings — so no area id is involved.
    /// </summary>
    public Task<bool> RecallSceneAsync(string sceneId, CancellationToken ct = default) =>
        PutAsync(
            $"scene/{sceneId}",
            JsonSerializer.Serialize(new HueSceneRecall(), HueJsonContext.Default.HueSceneRecall),
            ct);

    /// <summary>
    /// Switches an area off through its <c>grouped_light</c> service. That id comes from
    /// <see cref="Area.GroupedLightId"/> and is not the area's own id.
    /// </summary>
    public Task<bool> TurnGroupedLightOffAsync(string groupedLightId, CancellationToken ct = default) =>
        PutAsync(
            $"grouped_light/{groupedLightId}",
            JsonSerializer.Serialize(
                new HueGroupedLightPut { On = new HueOnState { On = false } },
                HueJsonContext.Default.HueGroupedLightPut),
            ct);

    // ---- Plumbing -------------------------------------------------------------

    private async Task<List<T>> GetAsync<T>(JsonTypeInfo<HueResponse<T>> typeInfo, string resourcePath, CancellationToken ct)
    {
        using var request = NewRequest(HttpMethod.Get, resourcePath);
        using var resp = await _http.SendAsync(request, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        var parsed = JsonSerializer.Deserialize(body, typeInfo)
                     ?? throw new HueApiException("Empty response from bridge.");
        ThrowIfReported(parsed.Errors, resp);
        return parsed.Data;
    }

    private async Task<bool> PutAsync(string resourcePath, string payload, CancellationToken ct)
    {
        using var request = NewRequest(HttpMethod.Put, resourcePath);
        request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var resp = await _http.SendAsync(request, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        // A v2 write answers with a reference to what it touched: {"data":[{"rid","rtype"}]}.
        var parsed = JsonSerializer.Deserialize(body, HueJsonContext.Default.HueResponseHueResourceReference);

        // Errors and transport status are checked before the body is judged unusable: a literal
        // "null" body on a failing status is a failure to report, not a quiet false.
        ThrowIfReported(parsed?.Errors ?? [], resp);
        return parsed is not null && resp.IsSuccessStatusCode && parsed.Data.Count > 0;
    }

    private HttpRequestMessage NewRequest(HttpMethod method, string resourcePath)
    {
        var request = new HttpRequestMessage(method, $"https://{Address}{BaseResourcePath}/{resourcePath}");
        request.Headers.TryAddWithoutValidation("hue-application-key", ApplicationKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    /// <summary>
    /// Turns a v2 <c>errors</c> array into an exception. v2 always answers with the envelope, so a
    /// bad key or a missing resource arrives as a populated <c>errors</c> list rather than as a
    /// differently-shaped body — there is nothing to sniff for.
    /// </summary>
    private static void ThrowIfReported(List<HueErrorEntry> errors, HttpResponseMessage response)
    {
        if (errors.Count > 0)
            throw new HueApiException(errors[0].Description ?? "Bridge returned an error.");

        // No errors reported and no success status: the body told us nothing useful, so report the
        // transport's verdict rather than pretending the call worked.
        if (!response.IsSuccessStatusCode)
            throw new HueApiException($"Bridge returned {(int)response.StatusCode} {response.ReasonPhrase}.");
    }
}
