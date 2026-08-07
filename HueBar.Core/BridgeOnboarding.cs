namespace HueBar.Core;

/// <summary>How pairing a typed-in address ended.</summary>
public enum BridgeOnboardingResult
{
    /// <summary>Paired, identified, saved and pinned.</summary>
    Connected,

    /// <summary>The certificate and the bridge's own <c>bridge_id</c> named different bridges.
    /// Nothing was saved.</summary>
    IdentityMismatch,

    /// <summary>The bridge refused for a reason other than the link button.</summary>
    BridgeError,

    /// <summary>The link button was never pressed before the deadline.</summary>
    TimedOut,
}

/// <summary>
/// What a freshly paired bridge says about itself: its immutable id, and the name its owner gave
/// it. Two fields because v2 keeps them on different resources — the id is on the bridge service,
/// the name on the device that owns it — and pairing wants both in one step.
/// </summary>
/// <param name="BridgeId">Null when the bridge could not be asked; identity then rests on the
/// certificate alone.</param>
public sealed record BridgeDescription(string? BridgeId, string? Name);

/// <param name="Bridge">The saved entry, on success only.</param>
/// <param name="PresentedId">Bridge id from the certificate, when one was seen.</param>
/// <param name="ReportedId">Bridge id from the bridge resource, when it answered.</param>
public sealed record BridgeOnboardingReport(
    BridgeOnboardingResult Result,
    BridgeEntry? Bridge = null,
    string? PresentedId = null,
    string? ReportedId = null,
    string? ErrorMessage = null);

/// <summary>
/// Pairing an address the user typed, start to finish: open first contact, run the link-button
/// loop, reconcile the two claims of identity, save and pin, and close first contact whatever
/// happened.
///
/// <para>This lives in Core rather than in the settings window because it is a sequence with an
/// invariant — the relaxed trust state it opens must be closed on every path out, including the
/// ones nobody thinks about. Left as UI glue it would be reproduced by tests rather than run by
/// them, and a divergence between the two would look exactly like passing.</para>
///
/// <para>The residual risk, stated plainly: an on-path attacker who owns a genuine Hue bridge
/// passes both checks. Their certificate really is Signify-issued and their <c>bridge_id</c> really
/// does agree with it, because both answers come from hardware they hold. Nothing here can
/// distinguish that from the intended bridge, because on first contact there is no id to pin
/// against — that is what first contact means. It is bounded by the user having typed the address
/// on their own network, and it ends when pairing does: the id is pinned from then on.</para>
/// </summary>
public static class BridgeOnboarding
{
    /// <param name="attemptPair">One pairing attempt against <paramref name="address"/> — normally
    /// <c>ip =&gt; client.PairAsync(ip, ct)</c>.</param>
    /// <param name="describeBridge">Asks the bridge who it is, using the freshly issued key.</param>
    /// <param name="waitBetweenAttempts">Awaited between attempts; injectable so tests do not sleep.</param>
    public static async Task<BridgeOnboardingReport> RunAsync(
        AppSettings settings,
        BridgeTrustRegistry trust,
        string address,
        Func<CancellationToken, Task<PairResult>> attemptPair,
        Func<string, CancellationToken, Task<BridgeDescription>> describeBridge,
        Func<CancellationToken, Task> waitBetweenAttempts,
        CancellationToken ct)
    {
        // No id is known for a typed-in address, so the certificate's name cannot be checked
        // against one yet. Inside this window a Signify-issued certificate is still required; only
        // the question of *which* bridge is deferred.
        trust.BeginFirstUse(address);
        try
        {
            var outcome = await BridgePairing.RunAsync(attemptPair, waitBetweenAttempts, ct);

            switch (outcome.Status)
            {
                case PairingStatus.BridgeError:
                    return new BridgeOnboardingReport(
                        BridgeOnboardingResult.BridgeError, ErrorMessage: outcome.ErrorMessage);

                case PairingStatus.TimedOut:
                    return new BridgeOnboardingReport(BridgeOnboardingResult.TimedOut);
            }

            var username = outcome.Username ?? "";

            // Pairing succeeded, so a handshake succeeded, so the certificate chained to a Hue root
            // and named itself. That name was recorded on the way through.
            var presentedId = trust.ObservedIdFor(address);

            var described = await describeBridge(username, ct);
            var identity = BridgeDirectory.ResolveIdentity(presentedId, described.BridgeId, address);

            if (identity.Outcome == BridgeIdentityOutcome.Disagreed)
                return new BridgeOnboardingReport(
                    BridgeOnboardingResult.IdentityMismatch,
                    PresentedId: identity.PresentedId,
                    ReportedId: identity.ReportedId);

            var entry = BridgeDirectory.Remember(
                settings, trust, identity.Id, address, username, described.Name);

            return new BridgeOnboardingReport(
                BridgeOnboardingResult.Connected,
                entry,
                identity.PresentedId,
                identity.ReportedId);
        }
        finally
        {
            // Every path out, including the cancellation that a pairing timeout arrives as. A
            // window left open would leave that address permanently willing to accept any genuine
            // Hue bridge in place of the one that belongs there.
            trust.EndFirstUse(address);
        }
    }
}
