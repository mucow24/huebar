using System.Security.Cryptography.X509Certificates;
using HueBar.Core;

namespace HueBar.Tests;

/// <summary>
/// The whole path a user takes, end to end, against a bridge that is fake in only one respect: it
/// is not on the network. Real TLS, a real certificate check, real v1 JSON, the production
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

    private static (HueClient, BridgeTrustRegistry) ClientTrusting(X509Certificate2 root)
    {
        var registry = new BridgeTrustRegistry();
        var client = new HueClient(
            BridgeHttp.CreateClient(registry, new BridgeCertificateValidator([root])));
        return (client, registry);
    }

    [Fact]
    public async Task A_bridge_typed_in_by_hand_pairs_over_tls_and_ends_up_pinned()
    {
        using var root = HueRoot();
        await using var bridge = FakeBridge.Start(root, BridgeId);
        var (client, trust) = ClientTrusting(root);
        var settings = new AppSettings();

        // 1. The user types an address. Nothing is known about it yet.
        trust.BeginFirstUse(bridge.Address);

        // 2. Pairing. This is the first TLS handshake, and it has to survive the certificate check
        //    with no pinned id to check against.
        var pairing = await client.PairAsync(bridge.Address);
        Assert.True(pairing.Success);

        // 3. The certificate named a bridge on the way through.
        var presented = trust.ObservedIdFor(bridge.Address);
        Assert.Equal(BridgeId, presented);

        // 4. The bridge's own account of itself, over the same validated connection.
        var config = await client.GetBridgeConfigAsync(bridge.Address, pairing.Username!);
        Assert.Equal(BridgeId, config!.BridgeId);

        // 5. The two agree, so the identity is settled and saved.
        var identity = BridgeDirectory.ResolveIdentity(presented, config.BridgeId, bridge.Address);
        Assert.Equal(BridgeIdentityOutcome.Agreed, identity.Outcome);
        BridgeDirectory.Remember(settings, trust, identity.Id, bridge.Address, pairing.Username!, config.Name);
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
        var (client, trust) = ClientTrusting(root);
        trust.Pin(bridge.Address, BridgeId);

        var groups = await client.GetGroupsAsync(bridge.Address, "KEY");
        var scenes = await client.GetScenesAsync(bridge.Address, "KEY");
        var rooms = RoomSceneMapper.BuildRooms(groups, scenes);

        // The exact shape the tray menu is built from.
        Assert.Equal(["Hallway", "Lounge"], rooms.Select(r => r.Name));
        Assert.Equal(["Bright", "Relax"], rooms.Single(r => r.Name == "Lounge").Scenes.Select(s => s.Name));

        Assert.True(await client.ActivateSceneAsync(bridge.Address, "KEY", "1", "sRelax"));
        Assert.True(await client.TurnGroupOffAsync(bridge.Address, "KEY", "1"));
    }

    [Fact]
    public async Task A_menu_can_be_built_from_a_bridge_reached_only_over_validated_tls()
    {
        // Joins the two halves the app is split into: bridge data fetched over a checked
        // connection, projected through the menu model the tray actually renders.
        using var root = HueRoot();
        await using var bridge = FakeBridge.Start(root, BridgeId);
        var (client, trust) = ClientTrusting(root);
        trust.Pin(bridge.Address, BridgeId);

        var rooms = RoomSceneMapper.BuildRooms(
            await client.GetGroupsAsync(bridge.Address, "KEY"),
            await client.GetScenesAsync(bridge.Address, "KEY"));

        var menu = TrayMenuModel.Build(isConnected: true, rooms);

        var lounge = Assert.IsType<TrayMenuSubmenu>(menu[1]);
        Assert.Equal("Lounge", lounge.Text);
        Assert.Contains(lounge.Items.OfType<TrayMenuItem>(), i => i.Text == "Relax");
    }

    [Fact]
    public async Task A_bridge_whose_certificate_is_not_signed_by_hue_is_refused_at_first_contact()
    {
        // Something on the network answering on the bridge's address with a certificate it made
        // itself, or signed with its own CA. The user typed the address; that must not be enough.
        using var realRoot = HueRoot();
        using var impostorRoot = TestCertificates.CreateEcRoot("root-bridge");
        await using var impostor = FakeBridge.Start(impostorRoot, BridgeId);
        var (client, trust) = ClientTrusting(realRoot);

        trust.BeginFirstUse(impostor.Address);

        await Assert.ThrowsAnyAsync<Exception>(() => client.PairAsync(impostor.Address));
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
        var (client, trust) = ClientTrusting(root);
        trust.Pin(replacement.Address, BridgeId);

        await Assert.ThrowsAnyAsync<Exception>(
            () => client.GetGroupsAsync(replacement.Address, "KEY"));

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
        var (client, trust) = ClientTrusting(root);

        trust.BeginFirstUse(bridge.Address);
        var pairing = await client.PairAsync(bridge.Address);
        var config = await client.GetBridgeConfigAsync(bridge.Address, pairing.Username!);

        var identity = BridgeDirectory.ResolveIdentity(
            trust.ObservedIdFor(bridge.Address), config!.BridgeId, bridge.Address);

        Assert.Equal(BridgeIdentityOutcome.Disagreed, identity.Outcome);
        Assert.Equal(BridgeId, identity.PresentedId);
        Assert.Equal("001788FFFEAAAAAA", identity.ReportedId);
    }

    [Fact]
    public async Task A_bridge_issued_through_an_intermediate_connects_over_a_real_handshake()
    {
        // Proves the outcome — a bridge issued through an intermediate is reachable — but not the
        // mechanism. Windows caches intermediates it sees during a handshake, so the freshly built
        // chain can find one in the OS store whether or not it was passed in; removing the threading
        // in BridgeHttp does not make this fail. That cache is exactly why the threading exists: it
        // turns "works if the platform happened to keep a copy" into something deterministic and
        // portable. BridgeCertificateValidatorTests covers the mechanism directly, on certificates
        // no handshake has ever seen.
        using var root = HueRoot();
        using var intermediate = TestCertificates.CreateIntermediate(root, "Hue Issuing CA 01");
        await using var bridge = FakeBridge.Start(intermediate, BridgeId, intermediate);
        var (client, trust) = ClientTrusting(root);
        trust.Pin(bridge.Address, BridgeId);

        var groups = await client.GetGroupsAsync(bridge.Address, "KEY");

        Assert.Equal("Lounge", groups["1"].Name);
    }

    [Fact]
    public async Task An_intermediate_chain_to_an_untrusted_root_is_still_refused()
    {
        // Sending a full chain must not become a way to supply your own trust. The path still has
        // to end at an anchor the client was configured with.
        using var realRoot = HueRoot();
        using var attackerRoot = TestCertificates.CreateEcRoot("root-bridge");
        using var attackerIntermediate = TestCertificates.CreateIntermediate(attackerRoot, "Hue Issuing CA 01");
        await using var bridge = FakeBridge.Start(
            attackerIntermediate, BridgeId, attackerIntermediate, attackerRoot);
        var (client, trust) = ClientTrusting(realRoot);
        trust.Pin(bridge.Address, BridgeId);

        await Assert.ThrowsAnyAsync<Exception>(() => client.GetGroupsAsync(bridge.Address, "KEY"));
    }

    [Fact]
    public async Task An_unpaired_address_is_refused_outright()
    {
        // No pin and no first-use window: the certificate is judged by ordinary public-CA rules,
        // which a Hue certificate can never satisfy. Fails closed, which is the point.
        using var root = HueRoot();
        await using var bridge = FakeBridge.Start(root, BridgeId);
        var (client, trust) = ClientTrusting(root);

        await Assert.ThrowsAnyAsync<Exception>(() => client.GetGroupsAsync(bridge.Address, "KEY"));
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
        var (client, trust) = ClientTrusting(root);
        trust.BeginFirstUse(bridge.Address);

        var result = await client.PairAsync(bridge.Address);

        Assert.False(result.Success);
        Assert.True(result.LinkButtonNotPressed);
    }
}
