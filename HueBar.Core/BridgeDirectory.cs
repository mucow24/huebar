namespace HueBar.Core;

/// <summary>
/// Keeps the saved bridge list and the certificate trust registry in step.
///
/// <para>These are two stores holding halves of the same fact — which bridges HueBar knows, and
/// which certificate each is allowed to present — and every operation has to touch both. Updating
/// one alone produces failures that look nothing like their cause: a forgotten bridge whose pin
/// survives silently refuses the next bridge to occupy its address, and a remembered bridge with no
/// pin refuses itself. Both halves live here so neither can be updated without the other, and so the
/// pairing is testable headlessly rather than living as glue in the settings window.</para>
/// </summary>
public static class BridgeDirectory
{
    /// <summary>
    /// Pins every saved bridge whose identity is actually known. Call after loading settings and
    /// after anything that changes the bridge list.
    /// </summary>
    /// <remarks>
    /// Entries whose <see cref="BridgeEntry.Id"/> is still just their IP are skipped. That is what a
    /// settings file migrated from the single-bridge era looks like: the bridge's real id was never
    /// recorded. Pinning an IP as though it were a bridge id would guarantee a name mismatch against
    /// the certificate and lock the bridge out with an error pointing nowhere near the cause.
    /// Leaving it unpinned makes it fail as "identity not established", which re-pairing fixes.
    /// </remarks>
    public static void SyncTrust(AppSettings settings, BridgeTrustRegistry trust)
    {
        foreach (var bridge in settings.Bridges)
        {
            if (!bridge.IsUsable || IdIsJustTheAddress(bridge))
                continue;
            trust.Pin(bridge.BridgeIp, bridge.Id);
        }
    }

    /// <summary>Adds or updates a bridge and pins its certificate identity in one step.</summary>
    public static BridgeEntry Remember(
        AppSettings settings,
        BridgeTrustRegistry trust,
        string id,
        string ip,
        string username,
        string? name = null)
    {
        var entry = settings.AddOrUpdateBridge(id, ip, username, name);
        trust.Pin(ip, id);
        return entry;
    }

    /// <summary>
    /// Forgets a bridge and drops its pin. No-op if no bridge has that id.
    /// </summary>
    public static void Forget(AppSettings settings, BridgeTrustRegistry trust, string id)
    {
        // Read the address before removing the entry — afterwards there is nothing left to find it
        // by, and the pin is keyed by address rather than by id.
        var entry = settings.Bridges.FirstOrDefault(b => b.Id == id);
        if (entry is not null)
            trust.Forget(entry.BridgeIp);

        settings.RemoveBridge(id);
    }

    private static bool IdIsJustTheAddress(BridgeEntry bridge) =>
        string.Equals(bridge.Id, bridge.BridgeIp, StringComparison.Ordinal);

    /// <summary>
    /// Reconciles the two independent statements of a freshly paired bridge's identity: the name on
    /// the certificate it presented, and the <c>bridge_id</c> its own bridge resource reports.
    ///
    /// <para>They come from different places — one signed by Signify at manufacture, one from the
    /// running API — so agreement is meaningful and disagreement is worth refusing over. Something
    /// relaying to one bridge while holding another's certificate is exactly what disagreement
    /// looks like.</para>
    /// </summary>
    /// <param name="presentedId">The bridge id on the certificate, if first contact observed one.</param>
    /// <param name="reportedId">The <c>bridge_id</c> from the bridge resource, if it answered.</param>
    /// <param name="address">Used as a last-resort id when neither source produced one, matching
    /// the pre-HTTPS behavior of keying an otherwise unidentifiable bridge by its address.</param>
    public static BridgeIdentity ResolveIdentity(string? presentedId, string? reportedId, string address)
    {
        bool hasPresented = !string.IsNullOrWhiteSpace(presentedId);
        bool hasReported = !string.IsNullOrWhiteSpace(reportedId);

        if (hasPresented && hasReported
            && !string.Equals(presentedId, reportedId, StringComparison.OrdinalIgnoreCase))
            return new BridgeIdentity(BridgeIdentityOutcome.Disagreed, "", presentedId, reportedId);

        // The certificate's name wins when both agree, and stands alone when the bridge did not
        // answer: it is what every later handshake is checked against, so pinning anything else
        // would lock the bridge out immediately afterwards.
        if (hasPresented)
            return new BridgeIdentity(BridgeIdentityOutcome.Agreed, presentedId!, presentedId, reportedId);

        if (hasReported)
            return new BridgeIdentity(BridgeIdentityOutcome.Agreed, reportedId!, presentedId, reportedId);

        return new BridgeIdentity(BridgeIdentityOutcome.Unproven, address, null, null);
    }
}

public enum BridgeIdentityOutcome
{
    /// <summary>The sources agree, or only one of them spoke.</summary>
    Agreed,

    /// <summary>The certificate and the API named different bridges. Do not save this.</summary>
    Disagreed,

    /// <summary>Neither source produced an id. The bridge is keyed by address and will not be
    /// pinned, so it has to be re-paired before HTTPS can verify it.</summary>
    Unproven,
}

/// <param name="Id">The id to save and pin. Empty when <see cref="BridgeIdentityOutcome.Disagreed"/>.</param>
public sealed record BridgeIdentity(
    BridgeIdentityOutcome Outcome,
    string Id,
    string? PresentedId,
    string? ReportedId);
