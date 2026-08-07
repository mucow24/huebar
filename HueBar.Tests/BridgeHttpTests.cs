using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using HueBar.Core;

namespace HueBar.Tests;

/// <summary>The trust decision for a single handshake, without a socket in sight.</summary>
public class BridgeHttpDecisionTests
{
    private const string BridgeId = "001788FFFE2A6682";
    private const string Host = "192.168.4.123";

    private static (BridgeTrustRegistry, BridgeCertificateValidator, X509Certificate2, X509Certificate2)
        Fixture()
    {
        var root = TestCertificates.CreateEcRoot("root-bridge");
        var leaf = TestCertificates.CreateBridgeLeaf(root, BridgeId);
        return (new BridgeTrustRegistry(), new BridgeCertificateValidator([root]), root, leaf);
    }

    [Fact]
    public void A_pinned_host_presenting_its_own_certificate_is_accepted()
    {
        var (registry, validator, root, leaf) = Fixture();
        using var _ = root;
        using var __ = leaf;
        registry.Pin(Host, BridgeId);

        Assert.True(BridgeHttp.ShouldAccept(
            registry, validator, Host, leaf, SslPolicyErrors.RemoteCertificateNameMismatch));
    }

    [Fact]
    public void The_platform_name_mismatch_is_expected_and_not_disqualifying()
    {
        // Bridges are reached by IP and name themselves by bridge id, so the platform *always*
        // reports a name mismatch here. If that were treated as fatal, nothing would ever connect;
        // if it were the only thing suppressed, nothing would ever be verified. It is replaced.
        var (registry, validator, root, leaf) = Fixture();
        using var _ = root;
        using var __ = leaf;
        registry.Pin(Host, BridgeId);

        Assert.True(BridgeHttp.ShouldAccept(
            registry,
            validator,
            Host,
            leaf,
            SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateChainErrors));
    }

    [Fact]
    public void A_pinned_host_presenting_another_bridges_certificate_is_refused()
    {
        var (registry, validator, root, leaf) = Fixture();
        using var _ = root;
        using var __ = leaf;
        registry.Pin(Host, "001788FFFEAAAAAA");

        Assert.False(BridgeHttp.ShouldAccept(
            registry, validator, Host, leaf, SslPolicyErrors.None));
    }

    [Fact]
    public void An_unknown_host_falls_back_to_ordinary_certificate_rules()
    {
        // discovery.meethue.com travels through the same client. It is a public host with a public
        // certificate and must keep being judged normally, not against Hue's private roots.
        var (registry, validator, root, leaf) = Fixture();
        using var _ = root;
        using var __ = leaf;

        Assert.True(BridgeHttp.ShouldAccept(
            registry, validator, "discovery.meethue.com", certificate: null, SslPolicyErrors.None));
        Assert.False(BridgeHttp.ShouldAccept(
            registry,
            validator,
            "discovery.meethue.com",
            certificate: null,
            SslPolicyErrors.RemoteCertificateChainErrors));
    }

    [Fact]
    public void First_contact_accepts_a_genuine_bridge_and_records_which_one_it_is()
    {
        // The manual-entry path: the user typed an address, so no id is known yet. Chaining to a
        // Signify root still proves it is a real bridge; the id it claims is kept for the caller
        // to reconcile against the bridge resource.
        var (registry, validator, root, leaf) = Fixture();
        using var _ = root;
        using var __ = leaf;
        registry.BeginFirstUse(Host);

        Assert.True(BridgeHttp.ShouldAccept(
            registry, validator, Host, leaf, SslPolicyErrors.RemoteCertificateNameMismatch));
        Assert.Equal(BridgeId, registry.ObservedIdFor(Host));
    }

    [Fact]
    public void First_contact_still_refuses_a_certificate_from_an_untrusted_authority()
    {
        // Otherwise "first use" would mean "anything on this address", which is the failure the
        // whole exercise exists to prevent.
        using var impostorRoot = TestCertificates.CreateEcRoot("root-bridge");
        using var impostorLeaf = TestCertificates.CreateBridgeLeaf(impostorRoot, BridgeId);
        using var realRoot = TestCertificates.CreateEcRoot("root-bridge");
        var registry = new BridgeTrustRegistry();
        var validator = new BridgeCertificateValidator([realRoot]);
        registry.BeginFirstUse(Host);

        Assert.False(BridgeHttp.ShouldAccept(
            registry, validator, Host, impostorLeaf, SslPolicyErrors.None));
        Assert.Null(registry.ObservedIdFor(Host));
    }

    [Fact]
    public void First_contact_refuses_a_self_signed_certificate()
    {
        // A self-signed certificate naming the right bridge is exactly what "first use means
        // anything on this address" would let through. It must not.
        using var root = TestCertificates.CreateEcRoot("root-bridge");
        using var selfIssued = TestCertificates.CreateSelfSignedLeaf(BridgeId);
        var registry = new BridgeTrustRegistry();
        var validator = new BridgeCertificateValidator([root]);
        registry.BeginFirstUse(Host);

        Assert.False(BridgeHttp.ShouldAccept(
            registry, validator, Host, selfIssued, SslPolicyErrors.None));
    }

    [Fact]
    public void Closing_the_first_contact_window_returns_the_host_to_ordinary_rules()
    {
        var (registry, validator, root, leaf) = Fixture();
        using var _ = root;
        using var __ = leaf;
        registry.BeginFirstUse(Host);
        registry.EndFirstUse(Host);

        Assert.False(BridgeHttp.ShouldAccept(
            registry, validator, Host, leaf, SslPolicyErrors.RemoteCertificateNameMismatch));
    }

    // ---- Address normalization -----------------------------------------------

    [Fact]
    public void A_pin_stored_against_an_address_with_a_port_is_found_by_host_alone()
    {
        // The certificate callback only ever sees Uri.Host, which has no port. A pin stored under
        // "192.168.4.123:443" would sit in the registry being looked up by nothing, and the bridge
        // would be refused with the reason recorded against a key nobody reads either.
        var registry = new BridgeTrustRegistry();
        registry.Pin("192.168.4.123:443", BridgeId);

        Assert.Equal(BridgeId, registry.PinnedIdFor("192.168.4.123"));
    }

    [Fact]
    public void A_first_use_window_opened_with_a_port_applies_to_the_host()
    {
        var registry = new BridgeTrustRegistry();
        registry.BeginFirstUse("192.168.4.123:443");

        Assert.True(registry.IsFirstUse("192.168.4.123"));
    }

    [Fact]
    public void Forgetting_by_address_with_a_port_clears_the_host_entry()
    {
        var registry = new BridgeTrustRegistry();
        registry.Pin("192.168.4.123", BridgeId);

        registry.Forget("192.168.4.123:443");

        Assert.Null(registry.PinnedIdFor("192.168.4.123"));
    }

    // ---- Explaining a refusal ------------------------------------------------

    [Fact]
    public void A_wrong_bridge_refusal_names_both_bridges()
    {
        // The message a user can act on: this address now holds a different bridge, here is which.
        var (registry, validator, root, leaf) = Fixture();
        using var _ = root;
        using var __ = leaf;
        registry.Pin(Host, "001788FFFEAAAAAA");

        BridgeHttp.ShouldAccept(registry, validator, Host, leaf, SslPolicyErrors.None);

        var rejection = registry.LastRejectionFor(Host);
        Assert.Equal(BridgeRejection.WrongBridge, rejection!.Reason);
        Assert.Equal(BridgeId, rejection.PresentedId);
        Assert.Equal("001788FFFEAAAAAA", rejection.ExpectedId);

        var described = BridgeHttp.DescribeLastRejection(registry, Host);
        Assert.Contains(BridgeId, described!);
        Assert.Contains("001788FFFEAAAAAA", described);
    }

    [Fact]
    public void A_first_contact_refusal_says_the_device_is_not_a_hue_bridge()
    {
        using var impostorRoot = TestCertificates.CreateEcRoot("root-bridge");
        using var impostorLeaf = TestCertificates.CreateBridgeLeaf(impostorRoot, BridgeId);
        using var realRoot = TestCertificates.CreateEcRoot("root-bridge");
        var registry = new BridgeTrustRegistry();
        var validator = new BridgeCertificateValidator([realRoot]);
        registry.BeginFirstUse(Host);

        BridgeHttp.ShouldAccept(registry, validator, Host, impostorLeaf, SslPolicyErrors.None);

        Assert.Equal(
            BridgeRejection.NotAGenuineBridge, registry.LastRejectionFor(Host)!.Reason);
        Assert.Contains("Hue bridge", BridgeHttp.DescribeLastRejection(registry, Host)!);
    }

    [Fact]
    public void A_later_success_clears_an_earlier_refusal()
    {
        // Otherwise a transient failure would keep explaining itself long after it stopped
        // happening, and the connect pane would blame certificates for an unrelated outage.
        var (registry, validator, root, leaf) = Fixture();
        using var _ = root;
        using var __ = leaf;

        registry.Pin(Host, "001788FFFEAAAAAA");
        BridgeHttp.ShouldAccept(registry, validator, Host, leaf, SslPolicyErrors.None);
        Assert.NotNull(registry.LastRejectionFor(Host));

        registry.Pin(Host, BridgeId);
        BridgeHttp.ShouldAccept(registry, validator, Host, leaf, SslPolicyErrors.None);

        Assert.Null(registry.LastRejectionFor(Host));
        Assert.Null(BridgeHttp.DescribeLastRejection(registry, Host));
    }

    [Fact]
    public void A_host_that_never_failed_has_nothing_to_explain()
    {
        // The caller falls back to its own message in this case, so a plain network outage is not
        // reported as a certificate problem.
        Assert.Null(BridgeHttp.DescribeLastRejection(new BridgeTrustRegistry(), Host));
    }

    [Fact]
    public void Forgetting_a_bridge_drops_its_pin()
    {
        var (registry, validator, root, leaf) = Fixture();
        using var _ = root;
        using var __ = leaf;
        registry.Pin(Host, BridgeId);
        registry.Forget(Host);

        Assert.Null(registry.PinnedIdFor(Host));
        Assert.False(BridgeHttp.ShouldAccept(
            registry, validator, Host, leaf, SslPolicyErrors.RemoteCertificateNameMismatch));
    }
}

/// <summary>
/// The handler, driven through a real TLS handshake against a local listener.
///
/// <para>This is the layer no stubbed <c>HttpMessageHandler</c> can reach. Every other test in this
/// suite replaces the transport, so a client that never attached its validation callback would pass
/// all of them and accept every certificate in production. Here the bytes actually go over a
/// socket, so the callback either runs or the test is lying about something observable.</para>
/// </summary>
public class BridgeHttpHandshakeTests
{
    private const string BridgeId = "001788FFFE2A6682";

    [Fact]
    public async Task A_pinned_bridge_certificate_completes_a_real_handshake()
    {
        using var root = TestCertificates.CreateEcRoot("root-bridge");
        using var serverCertificate = TlsListener.Usable(TestCertificates.CreateBridgeLeaf(root, BridgeId));
        await using var listener = TlsListener.Start(serverCertificate);

        var registry = new BridgeTrustRegistry();
        registry.Pin("127.0.0.1", BridgeId);
        using var client = BridgeHttp.CreateClient(registry, new BridgeCertificateValidator([root]));

        var body = await client.GetStringAsync($"https://127.0.0.1:{listener.Port}/apithe bridge resource");

        Assert.Equal("ok", body);
    }

    [Fact]
    public async Task A_certificate_for_a_different_bridge_fails_the_handshake()
    {
        using var root = TestCertificates.CreateEcRoot("root-bridge");
        using var serverCertificate = TlsListener.Usable(TestCertificates.CreateBridgeLeaf(root, BridgeId));
        await using var listener = TlsListener.Start(serverCertificate);

        var registry = new BridgeTrustRegistry();
        registry.Pin("127.0.0.1", "001788FFFEAAAAAA"); // some other bridge
        using var client = BridgeHttp.CreateClient(registry, new BridgeCertificateValidator([root]));

        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetStringAsync($"https://127.0.0.1:{listener.Port}/apithe bridge resource"));
    }

    [Fact]
    public async Task A_certificate_from_an_untrusted_authority_fails_the_handshake()
    {
        using var impostorRoot = TestCertificates.CreateEcRoot("root-bridge");
        using var realRoot = TestCertificates.CreateEcRoot("root-bridge");
        using var serverCertificate =
            TlsListener.Usable(TestCertificates.CreateBridgeLeaf(impostorRoot, BridgeId));
        await using var listener = TlsListener.Start(serverCertificate);

        var registry = new BridgeTrustRegistry();
        registry.Pin("127.0.0.1", BridgeId);
        using var client = BridgeHttp.CreateClient(registry, new BridgeCertificateValidator([realRoot]));

        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetStringAsync($"https://127.0.0.1:{listener.Port}/apithe bridge resource"));
    }
}

/// <summary>A minimal HTTPS server: enough to complete a handshake and answer once.</summary>
internal sealed class TlsListener : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _serving;

    public int Port { get; }

    private TlsListener(TcpListener listener, int port, X509Certificate2 certificate)
    {
        _listener = listener;
        Port = port;
        _serving = ServeAsync(certificate, _stopping.Token);
    }

    /// <summary>
    /// Re-imports a freshly built certificate through PKCS#12 so its private key is in a form
    /// Windows' TLS stack will accept. A certificate straight from <c>CertificateRequest</c> carries
    /// an ephemeral key that <c>AuthenticateAsServer</c> rejects outright.
    /// </summary>
    public static X509Certificate2 Usable(X509Certificate2 certificate)
    {
        using (certificate)
        {
            var pfx = certificate.Export(X509ContentType.Pfx);
            return X509CertificateLoader.LoadPkcs12(pfx, password: null);
        }
    }

    public static TlsListener Start(X509Certificate2 certificate)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        return new TlsListener(listener, port, certificate);
    }

    private async Task ServeAsync(X509Certificate2 certificate, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient connection;
            try
            {
                connection = await _listener.AcceptTcpClientAsync(ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (SocketException)
            {
                return;
            }

            _ = HandleAsync(connection, certificate, ct);
        }
    }

    private static async Task HandleAsync(TcpClient connection, X509Certificate2 certificate, CancellationToken ct)
    {
        using (connection)
        {
            try
            {
                await using var tls = new SslStream(connection.GetStream(), leaveInnerStreamOpen: false);
                await tls.AuthenticateAsServerAsync(certificate, false, checkCertificateRevocation: false);

                // Drain whatever the client sent so it is not left writing into a socket nobody is
                // reading. The content is irrelevant — this server answers the same way regardless.
                var scratch = new byte[4096];
                _ = await tls.ReadAsync(scratch, ct);

                var response = Encoding.ASCII.GetBytes(
                    "HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok");
                await tls.WriteAsync(response, ct);
                await tls.FlushAsync(ct);
            }
            catch
            {
                // A rejected certificate aborts the handshake here. That is the behavior under
                // test on the client side, not a fault of the listener.
            }
        }
    }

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
    }
}
