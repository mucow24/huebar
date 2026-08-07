using System.Security.Cryptography.X509Certificates;
using HueBar.Core;

namespace HueBar.Tests;

/// <summary>
/// The whole path a user takes, end to end, against a bridge that is fake in only one respect: it
/// is not on the network. Real TLS, a real certificate check, real CLIP v2 JSON, the production
/// <see cref="HueClient"/>.
///
/// <para>These exist to make the first run against actual hardware boring. Every failure mode they
/// cover is one that would otherwise be discovered while standing on a ladder holding a laptop.</para>
/// </summary>
public class EndToEndPairingTests
{
    private const string BridgeId = "001788FFFE2A6682";

    /// <summary>Stands in for Signify's root: the client is given this and nothing else.</summary>
    private static X509Certificate2 HueRoot() => TestCertificates.CreateEcRoot("root-bridge");

    private static (HttpClient, BridgeTrustRegistry) TransportTrusting(X509Certificate2 root)
    {
        var registry = new BridgeTrustRegistry();
        var http = BridgeHttp.CreateClient(registry, new BridgeCertificateValidator([root]));
        return (http, registry);
    }

    [Fact]
    public async Task A_bridge_typed_in_by_hand_pairs_over_tls_and_ends_up_pinned()
    {
        using var root = HueRoot();
        await using var bridge = FakeBridge.Start(root, BridgeId);
        var (http, trust) = TransportTrusting(root);
        var settings = new AppSettings();

        // 1. The user types an address. Nothing is known about it yet.
        trust.BeginFirstUse(bridge.Address);

        // 2. Pairing. This is the first TLS handshake, and it has to survive the certificate check
        //    with no pinned id to check against.
        var pairing = await HueClient.Unauthenticated(http).PairAsync(bridge.Address);
        Assert.True(pairing.Success);

        // 3. The certificate named a bridge on the way through.
        var presented = trust.ObservedIdFor(bridge.Address);
        Assert.Equal(BridgeId, presented);

        // 4. The bridge's own account of itself, over the same validated connection.
        var described = await new HueClient(http, bridge.Address, pairing.Username!).DescribeBridgeAsync();
        Assert.Equal(BridgeId, described.BridgeId);
        Assert.Equal("Fake Bridge", described.Name);

        // 5. The two agree, so the identity is settled and saved.
        var identity = BridgeDirectory.ResolveIdentity(presented, described.BridgeId, bridge.Address);
        Assert.Equal(BridgeIdentityOutcome.Agreed, identity.Outcome);
        BridgeDirectory.Remember(
            settings, trust, identity.Id, bridge.Address, pairing.Username!, described.Name);
        trust.EndFirstUse(bridge.Address);

        // 6. Pinned, and the relaxation is gone.
        Assert.Equal(BridgeId, trust.PinnedIdFor(bridge.Address));
        Assert.False(trust.IsFirstUse(bridge.Address));
        Assert.True(settings.IsConnected);
    }

    [Fact]
    public async Task Everything_the_tray_does_works_against_the_pinned_bridge()
    {
        // The steady state, which is what runs every time the menu opens. No first-use window is
        // ever opened here: this is purely the pinned path.
        using var root = HueRoot();
        await using var bridge = FakeBridge.Start(root, BridgeId);
        var (http, trust) = TransportTrusting(root);
        trust.Pin(bridge.Address, BridgeId);

        var hue = new HueClient(http, bridge.Address, "KEY");
        var areas = AreaMapper.BuildAreas(
            await hue.GetRoomsAsync(), await hue.GetZonesAsync(), await hue.GetScenesAsync());

        // The exact shape the tray menu is built from.
        Assert.Equal(["Downstairs", "Hallway", "Lounge"], areas.Select(a => a.Name));
        Assert.Equal(["Bright", "Relax"], areas.Single(a => a.Name == "Lounge").Scenes.Select(s => s.Name));

        Assert.True(await hue.RecallSceneAsync(FakeBridge.RelaxSceneId));
        Assert.True(await hue.TurnGroupedLightOffAsync(FakeBridge.LoungeGroupedLightId));
    }

    [Fact]
    public async Task A_menu_can_be_built_from_a_bridge_reached_only_over_validated_tls()
    {
        // Joins the two halves the app is split into: bridge data fetched over a checked
        // connection, projected through the menu model the tray actually renders.
        using var root = HueRoot();
        await using var bridge = FakeBridge.Start(root, BridgeId);
        var (http, trust) = TransportTrusting(root);
        trust.Pin(bridge.Address, BridgeId);

        var hue = new HueClient(http, bridge.Address, "KEY");
        var areas = AreaMapper.BuildAreas(
            await hue.GetRoomsAsync(), await hue.GetZonesAsync(), await hue.GetScenesAsync());

        var menu = TrayMenuModel.Build(isConnected: true, areas);

        // By name, not by index: the fake bridge serves a zone as well as two rooms, and they
        // interleave alphabetically. An index here would pin the sort order of unrelated fixtures.
        var lounge = menu.OfType<TrayMenuSubmenu>().Single(s => s.Text == "Lounge");
        Assert.Contains(lounge.Items.OfType<TrayMenuItem>(), i => i.Text == "Relax");
        Assert.Contains(menu.OfType<TrayMenuSubmenu>(), s => s.Text == "Downstairs");
    }

    [Fact]
    public async Task A_bridge_whose_certificate_is_not_signed_by_hue_is_refused_at_first_contact()
    {
        // Something on the network answering on the bridge's address with a certificate it made
        // itself, or signed with its own CA. The user typed the address; that must not be enough.
        using var realRoot = HueRoot();
        using var impostorRoot = TestCertificates.CreateEcRoot("root-bridge");
        await using var impostor = FakeBridge.Start(impostorRoot, BridgeId);
        var (http, trust) = TransportTrusting(realRoot);

        trust.BeginFirstUse(impostor.Address);

        await Assert.ThrowsAnyAsync<Exception>(() => HueClient.Unauthenticated(http).PairAsync(impostor.Address));
        Assert.Null(trust.ObservedIdFor(impostor.Address));
        Assert.Equal(
            BridgeRejection.NotAGenuineBridge,
            trust.LastRejectionFor(impostor.Address)!.Reason);
    }

    [Fact]
    public async Task A_replaced_bridge_at_a_pinned_address_is_refused_with_a_usable_message()
    {
        // Someone swaps the hardware without telling HueBar. The connection must fail, and the
        // failure has to be legible enough that the user knows to forget and re-pair.
        using var root = HueRoot();
        await using var replacement = FakeBridge.Start(root, "001788FFFEAAAAAA");
        var (http, trust) = TransportTrusting(root);
        trust.Pin(replacement.Address, BridgeId);

        await Assert.ThrowsAnyAsync<Exception>(
            () => new HueClient(http, replacement.Address, "KEY").GetRoomsAsync());

        var described = BridgeHttp.DescribeLastRejection(trust, replacement.Address);
        Assert.Contains("001788FFFEAAAAAA", described!);
        Assert.Contains(BridgeId, described);
    }

    [Fact]
    public async Task Pairing_is_refused_when_the_certificate_and_the_api_name_different_bridges()
    {
        // The cross-check earning its place: a genuine, correctly signed certificate in front of an
        // API that claims to be a different bridge.
        using var root = HueRoot();
        await using var bridge = FakeBridge.Start(root, BridgeId);
        bridge.ReportedBridgeId = "001788FFFEAAAAAA";
        var (http, trust) = TransportTrusting(root);

        trust.BeginFirstUse(bridge.Address);
        var pairing = await HueClient.Unauthenticated(http).PairAsync(bridge.Address);
        var described = await new HueClient(http, bridge.Address, pairing.Username!).DescribeBridgeAsync();

        var identity = BridgeDirectory.ResolveIdentity(
            trust.ObservedIdFor(bridge.Address), described.BridgeId, bridge.Address);

        Assert.Equal(BridgeIdentityOutcome.Disagreed, identity.Outcome);
        Assert.Equal(BridgeId, identity.PresentedId);
        Assert.Equal("001788FFFEAAAAAA", identity.ReportedId);
    }

    // Issuance through an intermediate is covered in BridgeCertificateValidatorTests, not here.
    // Two end-to-end attempts lived at this spot and were removed deliberately. They could not
    // isolate what they claimed to: Windows caches intermediates seen during a handshake, so the
    // client's rebuilt chain finds one whether or not the server offered it — stripping the
    // threading in BridgeHttp did not make them fail. Standing them up also requires the *server*
    // to build a chain for its own certificate against a root that exists in no machine store,
    // which is a fact about the test harness rather than about HueBar. The unit tests prove the
    // behaviour directly, on certificates no handshake has touched, and they demonstrably fail
    // when the mechanism is broken.

    [Fact]
    public async Task A_bridge_reporting_an_error_surfaces_it_through_the_whole_stack()
    {
        // v2's only failure shape, over a real connection: an unauthorized key answers 200 with a
        // populated errors array rather than a differently shaped body or a failing status. Nothing
        // downstream can sniff for that — it has to be read out of the envelope.
        using var root = HueRoot();
        await using var bridge = FakeBridge.Start(root, BridgeId);
        bridge.FailReadsWith = "Unauthorized user";
        var (http, trust) = TransportTrusting(root);
        trust.Pin(bridge.Address, BridgeId);

        var ex = await Assert.ThrowsAsync<HueApiException>(
            () => new HueClient(http, bridge.Address, "BADKEY").GetRoomsAsync());

        Assert.Equal("Unauthorized user", ex.Message);
    }

    [Fact]
    public async Task An_unpaired_address_is_refused_outright()
    {
        // No pin and no first-use window: the certificate is judged by ordinary public-CA rules,
        // which a Hue certificate can never satisfy. Fails closed, which is the point.
        using var root = HueRoot();
        await using var bridge = FakeBridge.Start(root, BridgeId);
        var (http, trust) = TransportTrusting(root);

        await Assert.ThrowsAnyAsync<Exception>(() => new HueClient(http, bridge.Address, "KEY").GetRoomsAsync());
        Assert.Equal(
            BridgeRejection.OrdinaryValidationFailed,
            trust.LastRejectionFor(bridge.Address)!.Reason);
    }

    [Fact]
    public async Task The_link_button_not_being_pressed_is_still_reported_as_such_over_tls()
    {
        // Regression guard: the retry loop keys on error type 101, and it would be easy for the
        // move to HTTPS to turn "not pressed yet" into an opaque transport failure — which would
        // mean standing at the bridge pressing a button that appears to do nothing.
        using var root = HueRoot();
        await using var bridge = FakeBridge.Start(root, BridgeId);
        bridge.LinkButtonPressed = false;
        var (http, trust) = TransportTrusting(root);
        trust.BeginFirstUse(bridge.Address);

        var result = await HueClient.Unauthenticated(http).PairAsync(bridge.Address);

        Assert.False(result.Success);
        Assert.True(result.LinkButtonNotPressed);
    }
}
