using HueBar.Core;

namespace HueBar.Tests;

/// <summary>
/// The pairing sequence the connect pane runs, executed rather than imitated — over real TLS
/// against a real bridge-shaped certificate, through the production <see cref="HueClient"/>.
///
/// <para>The invariant these exist to protect is that the first-contact window closes on every path
/// out. A leaked window leaves that address permanently willing to accept any genuine Hue bridge in
/// place of the one that belongs there, and nothing about the app would look wrong.</para>
/// </summary>
public class BridgeOnboardingTests
{
    private const string BridgeId = "001788FFFE2A6682";

    private static (HueClient, BridgeTrustRegistry, AppSettings) Fixture(
        System.Security.Cryptography.X509Certificates.X509Certificate2 root)
    {
        var trust = new BridgeTrustRegistry();
        var client = new HueClient(
            BridgeHttp.CreateClient(trust, new BridgeCertificateValidator([root])));
        return (client, trust, new AppSettings());
    }

    private static Task<BridgeOnboardingReport> Run(
        HueClient client,
        AppSettings settings,
        BridgeTrustRegistry trust,
        string address,
        CancellationToken ct = default) =>
        BridgeOnboarding.RunAsync(
            settings,
            trust,
            address,
            token => client.PairAsync(address, ct: token),
            (username, token) => client.GetBridgeConfigAsync(address, username, token),
            _ => Task.CompletedTask, // no waiting in tests
            ct);

    [Fact]
    public async Task Pairing_saves_the_bridge_pins_it_and_closes_first_contact()
    {
        using var root = TestCertificates.CreateEcRoot("root-bridge");
        await using var bridge = FakeBridge.Start(root, BridgeId);
        var (client, trust, settings) = Fixture(root);

        var report = await Run(client, settings, trust, bridge.Address);

        Assert.Equal(BridgeOnboardingResult.Connected, report.Result);
        Assert.Equal(BridgeId, report.Bridge!.Id);
        Assert.Equal(BridgeId, trust.PinnedIdFor(bridge.Address));
        Assert.False(trust.IsFirstUse(bridge.Address));
        Assert.True(settings.IsConnected);
    }

    [Fact]
    public async Task The_link_button_loop_retries_and_first_contact_survives_every_attempt()
    {
        // The gap this closes: real pairing polls until the button is pressed, so the first-contact
        // window has to hold across several handshakes. A single-shot test would never notice it
        // being closed or invalidated after the first failure.
        using var root = TestCertificates.CreateEcRoot("root-bridge");
        await using var bridge = FakeBridge.Start(root, BridgeId);
        bridge.LinkButtonPressed = false;
        var (client, trust, settings) = Fixture(root);

        int attempts = 0;
        var report = await BridgeOnboarding.RunAsync(
            settings,
            trust,
            bridge.Address,
            async token =>
            {
                // Press the button on the third attempt, as a person eventually would.
                if (++attempts == 3)
                    bridge.LinkButtonPressed = true;
                return await client.PairAsync(bridge.Address, ct: token);
            },
            (username, token) => client.GetBridgeConfigAsync(bridge.Address, username, token),
            _ => Task.CompletedTask,
            CancellationToken.None);

        Assert.Equal(BridgeOnboardingResult.Connected, report.Result);
        Assert.Equal(3, attempts);
        Assert.Equal(BridgeId, trust.PinnedIdFor(bridge.Address));
        Assert.False(trust.IsFirstUse(bridge.Address));
    }

    [Fact]
    public async Task A_timeout_closes_first_contact()
    {
        using var root = TestCertificates.CreateEcRoot("root-bridge");
        await using var bridge = FakeBridge.Start(root, BridgeId);
        bridge.LinkButtonPressed = false;
        var (client, trust, settings) = Fixture(root);

        using var deadline = new CancellationTokenSource();
        var report = await BridgeOnboarding.RunAsync(
            settings,
            trust,
            bridge.Address,
            token => client.PairAsync(bridge.Address, ct: token),
            (username, token) => client.GetBridgeConfigAsync(bridge.Address, username, token),
            _ =>
            {
                // The pairing deadline elapsing mid-wait, which arrives as a cancellation.
                deadline.Cancel();
                return Task.CompletedTask;
            },
            deadline.Token);

        Assert.Equal(BridgeOnboardingResult.TimedOut, report.Result);
        Assert.False(trust.IsFirstUse(bridge.Address));
        Assert.Empty(settings.Bridges);
    }

    [Fact]
    public async Task An_identity_mismatch_saves_nothing_pins_nothing_and_closes_first_contact()
    {
        using var root = TestCertificates.CreateEcRoot("root-bridge");
        await using var bridge = FakeBridge.Start(root, BridgeId);
        bridge.ReportedBridgeId = "001788FFFEAAAAAA";
        var (client, trust, settings) = Fixture(root);

        var report = await Run(client, settings, trust, bridge.Address);

        Assert.Equal(BridgeOnboardingResult.IdentityMismatch, report.Result);
        Assert.Equal(BridgeId, report.PresentedId);
        Assert.Equal("001788FFFEAAAAAA", report.ReportedId);
        Assert.Empty(settings.Bridges);
        Assert.Null(trust.PinnedIdFor(bridge.Address));
        Assert.False(trust.IsFirstUse(bridge.Address));
    }

    [Fact]
    public async Task A_refused_certificate_closes_first_contact_rather_than_leaving_it_open()
    {
        // The worst leak: pairing throws out of the middle of the sequence because the handshake
        // was refused. Without the finally, that address would stay relaxed indefinitely.
        using var realRoot = TestCertificates.CreateEcRoot("root-bridge");
        using var impostorRoot = TestCertificates.CreateEcRoot("root-bridge");
        await using var impostor = FakeBridge.Start(impostorRoot, BridgeId);
        var (client, trust, settings) = Fixture(realRoot);

        await Assert.ThrowsAnyAsync<Exception>(
            () => Run(client, settings, trust, impostor.Address));

        Assert.False(trust.IsFirstUse(impostor.Address));
        Assert.Empty(settings.Bridges);
    }

    [Fact]
    public async Task An_impostor_is_refused_before_anything_is_saved()
    {
        using var realRoot = TestCertificates.CreateEcRoot("root-bridge");
        using var impostorRoot = TestCertificates.CreateEcRoot("root-bridge");
        await using var impostor = FakeBridge.Start(impostorRoot, BridgeId);
        var (client, trust, settings) = Fixture(realRoot);

        await Assert.ThrowsAnyAsync<Exception>(
            () => Run(client, settings, trust, impostor.Address));

        Assert.Equal(
            BridgeRejection.NotAGenuineBridge, trust.LastRejectionFor(impostor.Address)!.Reason);
        Assert.Null(trust.PinnedIdFor(impostor.Address));
    }

    [Fact]
    public async Task A_paired_bridge_is_immediately_usable_over_the_pinned_connection()
    {
        // Pairing and steady state joined up: the pin the sequence leaves behind has to be the one
        // the very next request is checked against, with no reload in between.
        using var root = TestCertificates.CreateEcRoot("root-bridge");
        await using var bridge = FakeBridge.Start(root, BridgeId);
        var (client, trust, settings) = Fixture(root);

        var report = await Run(client, settings, trust, bridge.Address);
        Assert.Equal(BridgeOnboardingResult.Connected, report.Result);

        var groups = await client.GetGroupsAsync(bridge.Address, report.Bridge!.Username);
        var scenes = await client.GetScenesAsync(bridge.Address, report.Bridge.Username);
        var rooms = RoomSceneMapper.BuildRooms(groups, scenes);

        Assert.Equal(["Hallway", "Lounge"], rooms.Select(r => r.Name));
    }
}
