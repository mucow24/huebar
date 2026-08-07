using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace HueBar.Tests;

/// <summary>
/// A Hue bridge, as far as HueBar can tell: real TLS, a certificate shaped like a real bridge's,
/// and the CLIP v2 JSON the real API returns on the handful of routes HueBar uses.
///
/// <para>This exists because every other test in the suite replaces either the transport or the
/// certificate. Between them they prove the pieces; none of them proves the pieces fit. Here the
/// production <see cref="HueBar.Core.HueClient"/> talks over a socket, completes a handshake against
/// a certificate it must validate, and parses responses it did not stub — which is as close to the
/// real thing as can be reached without a bridge on the network.</para>
/// </summary>
internal sealed class FakeBridge : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly X509Certificate2 _certificate;
    private readonly SslStreamCertificateContext _certificateContext;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _serving;

    public int Port { get; }

    /// <summary>Where HueBar should be pointed. Includes the port, which a real bridge would not
    /// need — everything else about the address behaves the same.</summary>
    public string Address => $"127.0.0.1:{Port}";

    /// <summary>The key this bridge hands out when the link button has been "pressed".</summary>
    public string IssuedKey { get; init; } = "fake-application-key";

    /// <summary>The id this bridge reports from its bridge resource. Defaults to matching its
    /// certificate; set it differently to rehearse the two disagreeing.</summary>
    public string? ReportedBridgeId { get; set; }

    /// <summary>Set false to make pairing report "link button not pressed" instead of succeeding.</summary>
    public bool LinkButtonPressed { get; set; } = true;

    /// <summary>Every request path this bridge was asked for, in order.</summary>
    public List<string> Requests { get; } = new();

    private FakeBridge(
        TcpListener listener,
        int port,
        X509Certificate2 certificate,
        X509Certificate2[] intermediates,
        string certificateId)
    {
        _listener = listener;
        Port = port;
        _certificate = certificate;
        ReportedBridgeId = certificateId;

        // A certificate context is what makes the server send its intermediates alongside the leaf,
        // exactly as a real TLS server does. With none supplied this is just the leaf, matching how
        // today's bridges present themselves.
        _certificateContext = SslStreamCertificateContext.Create(
            certificate, new X509Certificate2Collection(intermediates), offline: true);

        _serving = ServeAsync(_stopping.Token);
    }

    /// <param name="issuer">The CA whose signature the client will be checking for.</param>
    /// <param name="bridgeId">The id the bridge's certificate names itself with.</param>
    /// <param name="intermediates">Certificates to send alongside the leaf. Empty for a bridge
    /// issued directly by a root, which is what real hardware does today.</param>
    public static FakeBridge Start(
        X509Certificate2 issuer,
        string bridgeId,
        params X509Certificate2[] intermediates)
    {
        // Round-trip through PKCS#12: a certificate straight from CertificateRequest carries an
        // ephemeral key that Windows' TLS stack refuses to serve with.
        X509Certificate2 usable;
        using (var fresh = TestCertificates.CreateBridgeLeaf(issuer, bridgeId))
            usable = X509CertificateLoader.LoadPkcs12(fresh.Export(X509ContentType.Pfx), password: null);

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return new FakeBridge(
            listener, ((IPEndPoint)listener.LocalEndpoint).Port, usable, intermediates, bridgeId);
    }

    private async Task ServeAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient connection;
            try
            {
                connection = await _listener.AcceptTcpClientAsync(ct);
            }
            catch (Exception) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (SocketException)
            {
                return;
            }

            _ = HandleAsync(connection, ct);
        }
    }

    private async Task HandleAsync(TcpClient connection, CancellationToken ct)
    {
        using (connection)
        {
            try
            {
                await using var tls = new SslStream(connection.GetStream(), leaveInnerStreamOpen: false);
                await tls.AuthenticateAsServerAsync(
                    new SslServerAuthenticationOptions
                    {
                        ServerCertificateContext = _certificateContext,
                        ClientCertificateRequired = false,
                        CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
                    },
                    ct);

                var buffer = new byte[8192];
                int read = await tls.ReadAsync(buffer, ct);
                if (read <= 0)
                    return;

                var request = Encoding.ASCII.GetString(buffer, 0, read);
                var body = Respond(RequestLine(request));

                var response = Encoding.UTF8.GetBytes(
                    "HTTP/1.1 200 OK\r\n"
                    + "Content-Type: application/json\r\n"
                    + $"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\n"
                    + "Connection: close\r\n\r\n"
                    + body);
                await tls.WriteAsync(response, ct);
                await tls.FlushAsync(ct);
            }
            catch
            {
                // A client that refuses the certificate aborts here. That is the behavior under
                // test on the client side, not a fault of this server.
            }
        }
    }

    /// <summary>"GET /clip/v2/resource/room HTTP/1.1" → "GET /clip/v2/resource/room".</summary>
    private static string RequestLine(string request)
    {
        var firstLine = request.Split("\r\n")[0];
        var parts = firstLine.Split(' ');
        return parts.Length >= 2 ? $"{parts[0]} {parts[1]}" : firstLine;
    }

    // Ids are fixed rather than generated so tests can assert against them by name. The shapes
    // below follow payloads captured from a real bridge: rooms reference devices, zones reference
    // lights, both carry exactly one grouped_light service, and every response is the same
    // {"errors":[],"data":[...]} envelope.
    public const string LoungeId = "11111111-1111-1111-1111-111111111111";
    public const string HallwayId = "22222222-2222-2222-2222-222222222222";
    public const string DownstairsZoneId = "33333333-3333-3333-3333-333333333333";
    public const string LoungeGroupedLightId = "aaaaaaaa-1111-1111-1111-111111111111";
    public const string HallwayGroupedLightId = "aaaaaaaa-2222-2222-2222-222222222222";
    public const string ZoneGroupedLightId = "aaaaaaaa-3333-3333-3333-333333333333";
    public const string RelaxSceneId = "bbbbbbbb-1111-1111-1111-111111111111";
    public const string BrightSceneId = "bbbbbbbb-2222-2222-2222-222222222222";
    public const string NightlightSceneId = "bbbbbbbb-3333-3333-3333-333333333333";
    public const string ZoneSceneId = "bbbbbbbb-4444-4444-4444-444444444444";
    public const string BridgeDeviceId = "cccccccc-1111-1111-1111-111111111111";

    /// <summary>The name reported for the bridge's owning device.</summary>
    public string ReportedName { get; set; } = "Fake Bridge";

    /// <summary>When set, every CLIP v2 read answers with this in <c>errors</c> and no data —
    /// v2's only failure shape, and the one an unauthorized key produces.</summary>
    public string? FailReadsWith { get; set; }

    private string Respond(string requestLine)
    {
        lock (Requests)
            Requests.Add(requestLine);

        var parts = requestLine.Split(' ');
        var method = parts.ElementAtOrDefault(0) ?? "";
        var path = parts.ElementAtOrDefault(1) ?? "";

        // Pairing is still minted at POST /api — Signify kept the old endpoint as the v2 onboarding
        // route — so this one response is genuinely v1-shaped.
        if (method == "POST" && path == "/api")
            return LinkButtonPressed
                ? $$"""[ { "success": { "username": "{{IssuedKey}}" } } ]"""
                : """[ { "error": { "type": 101, "address": "", "description": "link button not pressed" } } ]""";

        const string v2 = "/clip/v2/resource/";
        if (!path.StartsWith(v2, StringComparison.Ordinal))
            return Errors("resource not available");

        var resource = path[v2.Length..];

        // A write answers with a reference to what it touched, not with the resource itself.
        if (method == "PUT")
        {
            var id = resource.Split('/').ElementAtOrDefault(1) ?? "";
            var rtype = resource.Split('/').ElementAtOrDefault(0) ?? "";
            return $$"""{"errors":[],"data":[{"rid":"{{id}}","rtype":"{{rtype}}"}]}""";
        }

        if (FailReadsWith is { } failure)
            return Errors(failure);

        return resource switch
        {
            "bridge" => $$"""
                {"errors":[],"data":[{"id":"ffffffff-0000-0000-0000-000000000000",
                "bridge_id":"{{ReportedBridgeId}}",
                "owner":{"rid":"{{BridgeDeviceId}}","rtype":"device"},"type":"bridge"}]}
                """,

            $"device/{BridgeDeviceId}" => $$"""
                {"errors":[],"data":[{"id":"{{BridgeDeviceId}}",
                "metadata":{"name":"{{ReportedName}}","archetype":"bridge_v2"},"type":"device"}]}
                """,

            "room" => $$"""
                {"errors":[],"data":[
                  {"id":"{{LoungeId}}","id_v1":"/groups/1",
                   "children":[{"rid":"d1","rtype":"device"}],
                   "services":[{"rid":"{{LoungeGroupedLightId}}","rtype":"grouped_light"}],
                   "metadata":{"name":"Lounge","archetype":"living_room"},"type":"room"},
                  {"id":"{{HallwayId}}","id_v1":"/groups/2",
                   "children":[{"rid":"d2","rtype":"device"}],
                   "services":[{"rid":"{{HallwayGroupedLightId}}","rtype":"grouped_light"}],
                   "metadata":{"name":"Hallway","archetype":"hallway"},"type":"room"}]}
                """,

            "zone" => $$"""
                {"errors":[],"data":[
                  {"id":"{{DownstairsZoneId}}","id_v1":"/groups/3",
                   "children":[{"rid":"l1","rtype":"light"}],
                   "services":[{"rid":"{{ZoneGroupedLightId}}","rtype":"grouped_light"}],
                   "metadata":{"name":"Downstairs","archetype":"downstairs"},"type":"zone"}]}
                """,

            "scene" => $$"""
                {"errors":[],"data":[
                  {"id":"{{RelaxSceneId}}","metadata":{"name":"Relax"},
                   "group":{"rid":"{{LoungeId}}","rtype":"room"},
                   "status":{"active":"inactive"},"type":"scene"},
                  {"id":"{{BrightSceneId}}","metadata":{"name":"Bright"},
                   "group":{"rid":"{{LoungeId}}","rtype":"room"},
                   "status":{"active":"inactive"},"type":"scene"},
                  {"id":"{{NightlightSceneId}}","metadata":{"name":"Nightlight"},
                   "group":{"rid":"{{HallwayId}}","rtype":"room"},
                   "status":{"active":"inactive"},"type":"scene"},
                  {"id":"{{ZoneSceneId}}","metadata":{"name":"Evening"},
                   "group":{"rid":"{{DownstairsZoneId}}","rtype":"zone"},
                   "status":{"active":"inactive"},"type":"scene"}]}
                """,

            _ => Errors("resource not available"),
        };
    }

    private static string Errors(string description) =>
        $$"""{"errors":[{"description":"{{description}}"}],"data":[]}""";

    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync();
        _listener.Stop();
        try
        {
            await _serving;
        }
        catch
        {
            // Shutdown races are not interesting.
        }
        _stopping.Dispose();
        _certificate.Dispose();
    }
}
