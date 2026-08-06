using System.Security.Cryptography.X509Certificates;

namespace HueBar.Core;

/// <summary>Why a bridge certificate was accepted or rejected. Carried rather than logged so the
/// connect pane can say something specific, and so tests can assert on the reason instead of on a
/// bare boolean that passes for the wrong cause.</summary>
public enum BridgeTrust
{
    /// <summary>Chained to a configured trust anchor and the name matched. The good path.</summary>
    Trusted,

    /// <summary>The certificate's common name is not this bridge's id. Rejected even when the
    /// chain is otherwise valid: a genuine Signify-issued certificate belonging to a *different*
    /// bridge would chain perfectly, so the name is what ties the connection to the bridge the
    /// user actually paired with.</summary>
    WrongBridge,

    /// <summary>Did not chain to any anchor. A self-signed certificate — the classic
    /// man-in-the-middle shape, naming the right bridge but signed by nobody who could vouch for it
    /// — and an expired or wrong-issuer certificate all land here.</summary>
    Untrusted,
}

/// <summary>
/// Decides whether a certificate presented by a Hue bridge should be trusted.
///
/// <para>This exists as a separate, toolkit-free, network-free type for one reason: it is the part
/// of HTTPS support that can be wrong without anything failing visibly. A client that accepts every
/// certificate works perfectly against a real bridge and offers no protection whatsoever, and no
/// integration test distinguishes the two. Isolating the decision makes its failure modes ordinary
/// unit tests.</para>
///
/// <para>Bridges are reached by IP, and the certificate names the bridge id rather than an address,
/// so the platform's own hostname check can never pass. That check is therefore replaced here, not
/// merely suppressed — the name is still verified, against the bridge id instead of the host.</para>
/// </summary>
public sealed class BridgeCertificateValidator
{
    private readonly X509Certificate2[] _trustAnchors;
    private readonly DateTime? _verificationTimeUtc;

    /// <param name="trustAnchors">The CAs whose signature marks a certificate as genuinely
    /// Signify's. Plural because Signify publishes a bundle, not a single root: an active CA and a
    /// successor they may switch to. A client that anchors on only the current one keeps working
    /// right up until the day bridges start presenting the other, so both are trusted from the
    /// start. Empty means nothing can be trusted.</param>
    /// <param name="verificationTimeUtc">Clock override for tests. Null uses the current time.</param>
    public BridgeCertificateValidator(
        IEnumerable<X509Certificate2>? trustAnchors,
        DateTime? verificationTimeUtc = null)
    {
        _trustAnchors = trustAnchors?.ToArray() ?? [];
        _verificationTimeUtc = verificationTimeUtc;
    }

    /// <summary>
    /// Evaluates <paramref name="certificate"/> as the certificate of the bridge whose id is
    /// <paramref name="expectedBridgeId"/>.
    /// </summary>
    /// <param name="expectedBridgeId">The bridge id this connection is supposed to be reaching.
    /// Compared case-insensitively: cloud discovery reports ids in lower case and the bridge's own
    /// <c>/config</c> reports them in upper case, so a case-sensitive comparison would reject a
    /// bridge purely on which endpoint the id came from. Blank means the id is not yet known (first
    /// contact, before pairing), which no certificate can satisfy.</param>
    public BridgeTrust Evaluate(X509Certificate2 certificate, string? expectedBridgeId)
    {
        if (string.IsNullOrWhiteSpace(expectedBridgeId))
            return BridgeTrust.WrongBridge;

        // GetNameInfo rather than parsing Subject: a subject is a sequence of RDNs whose text form
        // varies by platform and by how many components the issuer included, and "contains CN=x" is
        // a substring check waiting to be fooled.
        var presentedName = certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
        if (!string.Equals(presentedName, expectedBridgeId, StringComparison.OrdinalIgnoreCase))
            return BridgeTrust.WrongBridge;

        return _trustAnchors.Length > 0 && ChainsToAnAnchor(certificate)
            ? BridgeTrust.Trusted
            : BridgeTrust.Untrusted;
    }

    private bool ChainsToAnAnchor(X509Certificate2 certificate)
    {
        using var chain = new X509Chain();

        // CustomRootTrust replaces the machine trust store outright, so a certificate that happens
        // to chain to some unrelated public CA is not accepted, and the test suite does not depend
        // on whatever is installed on the machine running it.
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;

        // All anchors go into one store and the chain is built once: the store is the set of roots
        // considered acceptable, so "chains to any of them" is what a single Build already answers.
        foreach (var anchor in _trustAnchors)
            chain.ChainPolicy.CustomTrustStore.Add(anchor);

        // Bridge certificates carry no reachable CRL or OCSP endpoint, and a bridge is commonly
        // used while the internet is down. Revocation checking would fail open or hang; neither is
        // better than not asking.
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;

        if (_verificationTimeUtc is { } when)
            chain.ChainPolicy.VerificationTime = when;

        return chain.Build(certificate);
    }

    /// <summary>
    /// The bridge id a certificate claims, but only if the certificate is genuinely Signify-issued.
    /// Null when it chains to nothing we trust.
    ///
    /// <para>This is the first-contact case: the user has typed an address for a bridge they have
    /// not paired with, so there is no known id to check the name against. Chaining is still
    /// checked, and that alone is a real guarantee — it says the thing answering is a genuine Hue
    /// bridge holding a Signify-issued certificate, not merely something willing to claim it. What
    /// remains unproven is *which* bridge, and the user answered that by typing the address.</para>
    /// </summary>
    public string? IdentifyGenuineBridge(X509Certificate2 certificate)
    {
        if (_trustAnchors.Length == 0 || !ChainsToAnAnchor(certificate))
            return null;

        var presentedName = certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
        return string.IsNullOrWhiteSpace(presentedName) ? null : presentedName;
    }
}
