using HueBar.Core;

namespace HueBar.Tests;

/// <summary>
/// Keeping the saved bridge list and the certificate pins in step. Each test here is a way the two
/// can drift apart, and drift shows up as a TLS failure pointing nowhere near its cause.
/// </summary>
public class BridgeDirectoryTests
{
    private const string BridgeId = "001788FFFE2A6682";
    private const string OtherBridgeId = "001788FFFEAAAAAA";
    private const string Ip = "192.168.4.123";

    private static AppSettings SettingsWith(params BridgeEntry[] bridges)
    {
        var settings = new AppSettings();
        settings.Bridges.AddRange(bridges);
        settings.ActiveBridgeId = bridges.FirstOrDefault()?.Id;
        return settings;
    }

    private static BridgeEntry Entry(string id, string ip, string applicationKey = "KEY") =>
        new() { Id = id, BridgeIp = ip, ApplicationKey = applicationKey };

    // ---- SyncTrust -----------------------------------------------------------

    [Fact]
    public void Syncing_pins_every_saved_bridge_whose_identity_is_known()
    {
        var settings = SettingsWith(Entry(BridgeId, Ip), Entry(OtherBridgeId, "192.168.4.99"));
        var trust = new BridgeTrustRegistry();

        BridgeDirectory.SyncTrust(settings, trust);

        Assert.Equal(BridgeId, trust.PinnedIdFor(Ip));
        Assert.Equal(OtherBridgeId, trust.PinnedIdFor("192.168.4.99"));
    }

    [Fact]
    public void Syncing_skips_a_migrated_entry_whose_id_is_still_its_address()
    {
        // A settings file from the single-bridge era carries the IP as the id, because the bridge's
        // real id was never recorded. Pinning that would assert the certificate should be named
        // "192.168.4.123", which no bridge will ever present.
        var settings = SettingsWith(Entry(id: Ip, ip: Ip));
        var trust = new BridgeTrustRegistry();

        BridgeDirectory.SyncTrust(settings, trust);

        Assert.Null(trust.PinnedIdFor(Ip));
    }

    [Fact]
    public void Syncing_skips_an_entry_with_no_credentials()
    {
        var settings = SettingsWith(Entry(BridgeId, Ip, applicationKey: ""));
        var trust = new BridgeTrustRegistry();

        BridgeDirectory.SyncTrust(settings, trust);

        Assert.Null(trust.PinnedIdFor(Ip));
    }

    // ---- Remember ------------------------------------------------------------

    [Fact]
    public void Remembering_a_bridge_saves_it_and_pins_it_together()
    {
        var settings = new AppSettings();
        var trust = new BridgeTrustRegistry();

        BridgeDirectory.Remember(settings, trust, BridgeId, Ip, "KEY", "Hall");

        Assert.Equal(BridgeId, settings.ActiveBridge!.Id);
        Assert.Equal("Hall", settings.ActiveBridge.Name);
        Assert.Equal(BridgeId, trust.PinnedIdFor(Ip));
    }

    // ---- Forget --------------------------------------------------------------

    [Fact]
    public void Forgetting_a_bridge_removes_it_and_drops_its_pin_together()
    {
        var settings = SettingsWith(Entry(BridgeId, Ip));
        var trust = new BridgeTrustRegistry();
        BridgeDirectory.SyncTrust(settings, trust);

        BridgeDirectory.Forget(settings, trust, BridgeId);

        Assert.Empty(settings.Bridges);
        Assert.Null(trust.PinnedIdFor(Ip));
    }

    [Fact]
    public void A_replacement_bridge_at_the_same_address_is_not_blocked_by_the_old_pin()
    {
        // The regression this class exists for. Removing the saved entry without dropping the pin
        // leaves the old bridge's identity guarding the address, and because a pin is consulted
        // ahead of the first-contact window, pairing the new bridge is refused against the identity
        // of a bridge the user already told HueBar to forget.
        var settings = SettingsWith(Entry(BridgeId, Ip));
        var trust = new BridgeTrustRegistry();
        BridgeDirectory.SyncTrust(settings, trust);

        BridgeDirectory.Forget(settings, trust, BridgeId);
        BridgeDirectory.Remember(settings, trust, OtherBridgeId, Ip, "NEWKEY");

        Assert.Equal(OtherBridgeId, trust.PinnedIdFor(Ip));
        Assert.Equal(OtherBridgeId, Assert.Single(settings.Bridges).Id);
    }

    [Fact]
    public void Forgetting_an_unknown_bridge_changes_nothing()
    {
        var settings = SettingsWith(Entry(BridgeId, Ip));
        var trust = new BridgeTrustRegistry();
        BridgeDirectory.SyncTrust(settings, trust);

        BridgeDirectory.Forget(settings, trust, "not-a-bridge-we-know");

        Assert.Single(settings.Bridges);
        Assert.Equal(BridgeId, trust.PinnedIdFor(Ip));
    }

    [Fact]
    public void Forgetting_one_of_two_bridges_leaves_the_other_pinned()
    {
        var settings = SettingsWith(Entry(BridgeId, Ip), Entry(OtherBridgeId, "192.168.4.99"));
        var trust = new BridgeTrustRegistry();
        BridgeDirectory.SyncTrust(settings, trust);

        BridgeDirectory.Forget(settings, trust, BridgeId);

        Assert.Null(trust.PinnedIdFor(Ip));
        Assert.Equal(OtherBridgeId, trust.PinnedIdFor("192.168.4.99"));
    }
}
