using System.Collections.Concurrent;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace HueBar.Core;

/// <summary>
/// Which bridge is expected at which address, and which addresses are currently being met for the
/// first time.
///
/// <para>The certificate callback fires deep inside the TLS handshake with nothing but the request
/// and the certificate, so everything it needs to make a decision has to be reachable from here.
/// Keyed by host because that is the only thing the callback can correlate on.</para>
/// </summary>
public sealed class BridgeTrustRegistry
{
    private readonly ConcurrentDictionary<string, string> _pinned =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, byte> _firstUse =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, string> _observed =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Reduces an address to the host the certificate callback will see.
    ///
    /// <para>The callback only ever has <see cref="Uri.Host"/> to correlate on, which carries no
    /// port. An address stored with one — <c>192.168.4.123:443</c> — would therefore be pinned under
    /// a key nothing ever looks up, and the bridge would be refused with no indication why. Every
    /// entry point normalizes so that cannot happen, whatever the caller passes in.</para>
    /// </summary>
    private static string Normalize(string host) =>
        Uri.TryCreate($"https://{host}", UriKind.Absolute, out var uri) ? uri.Host : host;

    /// <summary>Records that <paramref name="host"/> is known to be the bridge with this id. From
    /// then on a certificate naming anything else is refused.</summary>
    public void Pin(string host, string bridgeId) => _pinned[Normalize(host)] = bridgeId;

    /// <summary>The id expected at <paramref name="host"/>, or null if none is pinned.</summary>
    public string? PinnedIdFor(string host) =>
        _pinned.TryGetValue(Normalize(host), out var id) ? id : null;

    public void Forget(string host)
    {
        var key = Normalize(host);
        _pinned.TryRemove(key, out _);
        _firstUse.TryRemove(key, out _);
        _observed.TryRemove(key, out _);
        _rejections.TryRemove(key, out _);
    }

    /// <summary>
    /// Opens a first-contact window for <paramref name="host"/>: the certificate must still be
    /// Signify-issued, but its name is recorded rather than checked. Scoped deliberately — it is
    /// opened around pairing an address the user typed and closed immediately after, so the
    /// relaxation cannot outlive the moment that justifies it.
    /// </summary>
    public void BeginFirstUse(string host)
    {
        var key = Normalize(host);
        _firstUse[key] = 0;
        _observed.TryRemove(key, out _);
    }

    public void EndFirstUse(string host)
    {
        var key = Normalize(host);
        _firstUse.TryRemove(key, out _);

        // The observed name is scratch space for the caller to reconcile against the bridge resource while the
        // window is open. Clearing it here as well as in BeginFirstUse keeps it from outliving the
        // only state in which reading it means anything.
        _observed.TryRemove(key, out _);
    }

    public bool IsFirstUse(string host) => _firstUse.ContainsKey(Normalize(host));

    /// <summary>The bridge id the certificate at <paramref name="host"/> presented during a
    /// first-contact window. The caller compares it against the id the bridge resource reports and pins
    /// only when the two agree.</summary>
    public string? ObservedIdFor(string host) =>
        _observed.TryGetValue(Normalize(host), out var id) ? id : null;

    internal void RecordObserved(string host, string bridgeId) => _observed[Normalize(host)] = bridgeId;

    private readonly ConcurrentDictionary<string, BridgeRejectionInfo> _rejections =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Why the last handshake with <paramref name="host"/> was refused, or null if the last one was
    /// fine.
    ///
    /// <para>This exists because a rejected certificate reaches the caller as a bare
    /// <see cref="HttpRequestException"/> reading "The SSL connection could not be established" —
    /// the callback's only channel back to the TLS stack is a bool, and the reason it computed is
    /// otherwise thrown away. Recording it here is what lets the connect pane say which bridge
    /// answered instead of blaming the network.</para>
    /// </summary>
    public BridgeRejectionInfo? LastRejectionFor(string host) =>
        _rejections.TryGetValue(Normalize(host), out var info) ? info : null;

    internal void RecordRejection(string host, BridgeRejectionInfo info) =>
        _rejections[Normalize(host)] = info;

    internal void ClearRejection(string host) => _rejections.TryRemove(Normalize(host), out _);
}

/// <summary>Why a bridge's certificate was refused.</summary>
public enum BridgeRejection
{
    /// <summary>The handshake produced no certificate at all.</summary>
    NoCertificate,

    /// <summary>First contact: the certificate did not chain to any Hue root, so whatever answered
    /// is not a Hue bridge (or is presenting a certificate it made itself).</summary>
    NotAGenuineBridge,

    /// <summary>A real, trusted certificate — belonging to a different bridge than the one pinned
    /// to this address.</summary>
    WrongBridge,

    /// <summary>The name matched but the certificate did not chain to a Hue root.</summary>
    UntrustedIssuer,

    /// <summary>A host that is not a bridge failed ordinary certificate validation.</summary>
    OrdinaryValidationFailed,
}

/// <param name="Reason">What was wrong.</param>
/// <param name="PresentedId">The bridge id the certificate named, when it named one.</param>
/// <param name="ExpectedId">The bridge id pinned to that address, when one was pinned.</param>
public sealed record BridgeRejectionInfo(
    BridgeRejection Reason,
    string? PresentedId = null,
    string? ExpectedId = null);

/// <summary>
/// Builds the <see cref="HttpClient"/> HueBar talks to bridges through, with bridge certificate
/// validation attached.
/// </summary>
public static class BridgeHttp
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The whole trust decision for one TLS handshake, as a plain function so it can be tested
    /// without a socket.
    /// </summary>
    /// <param name="host">The host the request is addressed to.</param>
    /// <param name="certificate">What the server presented. Null means the handshake produced no
    /// certificate at all, which is never acceptable for a host we are treating as a bridge.</param>
    /// <param name="sslPolicyErrors">The platform's own verdict, used only for hosts that are not
    /// bridges.</param>
    /// <param name="platformChain">The chain the platform assembled during the handshake. Its
    /// non-leaf elements are the only place any certificate the server sent *alongside* its leaf
    /// appears — the validator rebuilds the chain from scratch, so without these it can only verify
    /// leaves issued directly by a root. Today's bridges are, but discarding this would make that a
    /// silent requirement rather than a happy fact.</param>
    public static bool ShouldAccept(
        BridgeTrustRegistry registry,
        BridgeCertificateValidator validator,
        string? host,
        X509Certificate2? certificate,
        SslPolicyErrors sslPolicyErrors,
        X509Chain? platformChain = null)
    {
        if (string.IsNullOrWhiteSpace(host))
            return false;

        var pinnedId = registry.PinnedIdFor(host);
        bool isFirstUse = registry.IsFirstUse(host);

        // Not a bridge at all. https://discovery.meethue.com/ travels through this same client and
        // is a public host with a public certificate: it must keep being judged by ordinary rules
        // rather than against a bundle of Hue roots it will never chain to.
        if (pinnedId is null && !isFirstUse)
            return Decide(
                registry,
                host,
                sslPolicyErrors == SslPolicyErrors.None,
                new BridgeRejectionInfo(BridgeRejection.OrdinaryValidationFailed));

        if (certificate is null)
            return Decide(registry, host, false, new BridgeRejectionInfo(BridgeRejection.NoCertificate));

        var offered = IntermediatesFrom(platformChain, certificate);

        if (pinnedId is not null)
        {
            var trust = validator.Evaluate(certificate, pinnedId, offered);
            if (trust is BridgeTrust.Trusted)
                return Decide(registry, host, true, null);

            // WrongBridge and Untrusted are worth telling apart: one means the address now hosts a
            // different bridge, the other means whatever is there cannot prove it is a bridge.
            var presented = certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
            var reason = trust == BridgeTrust.WrongBridge
                ? BridgeRejection.WrongBridge
                : BridgeRejection.UntrustedIssuer;
            return Decide(registry, host, false, new BridgeRejectionInfo(reason, presented, pinnedId));
        }

        // First contact: prove it is a real bridge, and remember which one it says it is.
        var observedId = validator.IdentifyGenuineBridge(certificate, offered);
        if (observedId is null)
            return Decide(
                registry, host, false, new BridgeRejectionInfo(BridgeRejection.NotAGenuineBridge));

        registry.RecordObserved(host, observedId);
        return Decide(registry, host, true, null);
    }

    /// <summary>
    /// The certificates the server sent besides its leaf, pulled out of the platform's chain.
    ///
    /// <para>The leaf is excluded because it is what the chain is being built <em>for</em>. Roots are
    /// not filtered out: an untrusted one is inert here, since the chain still has to terminate at a
    /// configured anchor, and filtering would mean deciding what counts as a root before the chain
    /// builder has had its say.</para>
    /// </summary>
    private static X509Certificate2[] IntermediatesFrom(X509Chain? chain, X509Certificate2 leaf)
    {
        if (chain is null)
            return [];

        return chain.ChainElements
            .Select(element => element.Certificate)
            .Where(certificate => !certificate.RawDataMemory.Span.SequenceEqual(leaf.RawDataMemory.Span))
            .ToArray();
    }

    /// <summary>Records the outcome against the host so a failure can be explained later, and
    /// returns it unchanged.</summary>
    private static bool Decide(
        BridgeTrustRegistry registry,
        string host,
        bool accepted,
        BridgeRejectionInfo? rejection)
    {
        if (accepted)
            registry.ClearRejection(host);
        else if (rejection is not null)
            registry.RecordRejection(host, rejection);
        return accepted;
    }

    /// <summary>
    /// A sentence explaining the last certificate refusal at <paramref name="host"/>, or null if
    /// there wasn't one — in which case the failure really was the network and the caller should say
    /// so instead.
    /// </summary>
    public static string? DescribeLastRejection(BridgeTrustRegistry registry, string host)
    {
        var info = registry.LastRejectionFor(host);
        return info?.Reason switch
        {
            null => null,

            BridgeRejection.WrongBridge =>
                $"The device at {host} is a genuine Hue bridge, but it is bridge {info.PresentedId}, "
                + $"not {info.ExpectedId} which HueBar paired with. If you replaced the bridge, "
                + "forget the old one and pair this one.",

            BridgeRejection.NotAGenuineBridge =>
                $"Whatever is at {host} could not prove it is a Hue bridge: its certificate is not "
                + "signed by Philips Hue. Check the address.",

            BridgeRejection.UntrustedIssuer =>
                $"The certificate at {host} names the right bridge but is not signed by Philips Hue, "
                + "so it cannot be trusted.",

            BridgeRejection.NoCertificate =>
                $"{host} did not present a certificate, so HueBar cannot confirm it is your bridge.",

            BridgeRejection.OrdinaryValidationFailed =>
                $"The secure connection to {host} could not be verified.",

            _ => null,
        };
    }

    /// <summary>
    /// The handler HueBar uses in production. Separate from <see cref="CreateClient"/> so a test
    /// can drive the real, fully configured handler against a local TLS listener — the callback
    /// being attached at all is not something any stubbed handler can demonstrate.
    /// </summary>
    public static HttpClientHandler CreateHandler(
        BridgeTrustRegistry registry,
        BridgeCertificateValidator validator)
    {
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (request, certificate, chain, errors) =>
                ShouldAccept(registry, validator, request.RequestUri?.Host, certificate, errors, chain),
        };
        return handler;
    }

    /// <summary>A client wired to validate bridge certificates against Signify's published roots.</summary>
    public static HttpClient CreateClient(BridgeTrustRegistry registry) =>
        CreateClient(registry, new BridgeCertificateValidator(HueRootCertificates.Load()));

    public static HttpClient CreateClient(
        BridgeTrustRegistry registry,
        BridgeCertificateValidator validator) =>
        new(CreateHandler(registry, validator)) { Timeout = DefaultTimeout };
}
