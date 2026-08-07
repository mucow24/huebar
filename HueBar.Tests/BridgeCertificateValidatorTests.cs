using System.Security.Cryptography.X509Certificates;
using HueBar.Core;

namespace HueBar.Tests;

/// <summary>
/// The accept/reject decisions for a bridge's certificate. Every case here is a way HTTPS can be
/// present and worthless, which is why they are pinned individually rather than covered by one
/// "valid certificate is accepted" test.
/// </summary>
public class BridgeCertificateValidatorTests
{
    private const string BridgeId = "001788fffe123456";

    /// <summary>Well inside every certificate's validity window unless a test says otherwise.</summary>
    private static readonly DateTime Now = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_certificate_from_the_anchor_naming_this_bridge_is_trusted()
    {
        using var root = TestCertificates.CreateRoot();
        using var leaf = TestCertificates.CreateLeaf(root, BridgeId);
        var validator = new BridgeCertificateValidator([root], verificationTimeUtc: Now);

        Assert.Equal(BridgeTrust.Trusted, validator.Evaluate(leaf, BridgeId));
    }

    [Fact]
    public void The_bridge_id_is_matched_regardless_of_case()
    {
        // Cloud discovery reports the id lower case; the bridge's own bridge resource reports it upper
        // case. Both reach this comparison depending on how the bridge was added.
        using var root = TestCertificates.CreateRoot();
        using var leaf = TestCertificates.CreateLeaf(root, BridgeId);
        var validator = new BridgeCertificateValidator([root], verificationTimeUtc: Now);

        Assert.Equal(BridgeTrust.Trusted, validator.Evaluate(leaf, "001788FFFE123456"));
    }

    [Fact]
    public void A_valid_certificate_belonging_to_a_different_bridge_is_rejected()
    {
        // The failure this exists to prevent: a certificate genuinely issued by Signify, to a real
        // bridge, that is not the bridge the user paired with. It chains perfectly. Only the name
        // separates it from the right one.
        using var root = TestCertificates.CreateRoot();
        using var leaf = TestCertificates.CreateLeaf(root, "001788fffeABCDEF");
        var validator = new BridgeCertificateValidator([root], verificationTimeUtc: Now);

        Assert.Equal(BridgeTrust.WrongBridge, validator.Evaluate(leaf, BridgeId));
    }

    [Fact]
    public void A_certificate_from_an_unrelated_authority_is_rejected_even_with_the_right_name()
    {
        using var trustedRoot = TestCertificates.CreateRoot("Signify");
        using var attackerRoot = TestCertificates.CreateRoot("Someone Else");
        using var leaf = TestCertificates.CreateLeaf(attackerRoot, BridgeId);
        var validator = new BridgeCertificateValidator([trustedRoot], verificationTimeUtc: Now);

        Assert.Equal(BridgeTrust.Untrusted, validator.Evaluate(leaf, BridgeId));
    }

    [Fact]
    public void A_self_signed_certificate_naming_the_right_bridge_is_rejected()
    {
        // The classic man-in-the-middle shape: a certificate that names the bridge correctly but
        // is signed by nobody who could vouch for it. Anything on the network can produce one, so
        // chaining to a trusted root is the whole point.
        using var root = TestCertificates.CreateRoot();
        using var leaf = TestCertificates.CreateSelfSignedLeaf(BridgeId);
        var validator = new BridgeCertificateValidator([root], verificationTimeUtc: Now);

        Assert.Equal(BridgeTrust.Untrusted, validator.Evaluate(leaf, BridgeId));
    }

    [Fact]
    public void An_expired_certificate_from_the_anchor_is_rejected()
    {
        using var root = TestCertificates.CreateRoot();
        using var leaf = TestCertificates.CreateLeaf(
            root,
            BridgeId,
            notBefore: new DateTimeOffset(2021, 1, 1, 0, 0, 0, TimeSpan.Zero),
            notAfter: new DateTimeOffset(2022, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var validator = new BridgeCertificateValidator([root], verificationTimeUtc: Now);

        Assert.Equal(BridgeTrust.Untrusted, validator.Evaluate(leaf, BridgeId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_connection_with_no_expected_bridge_id_is_never_trusted(string? expected)
    {
        // Before pairing there is no id to check against. That must fail closed rather than
        // degrade into "any certificate will do".
        using var root = TestCertificates.CreateRoot();
        using var leaf = TestCertificates.CreateLeaf(root, BridgeId);
        var validator = new BridgeCertificateValidator([root], verificationTimeUtc: Now);

        Assert.Equal(BridgeTrust.WrongBridge, validator.Evaluate(leaf, expected));
    }

    [Fact]
    public void With_no_anchor_and_no_opt_in_nothing_is_trusted()
    {
        using var root = TestCertificates.CreateRoot();
        using var leaf = TestCertificates.CreateLeaf(root, BridgeId);
        var validator = new BridgeCertificateValidator(trustAnchors: null, verificationTimeUtc: Now);

        Assert.Equal(BridgeTrust.Untrusted, validator.Evaluate(leaf, BridgeId));
    }

    // ---- The real bridge's shape ---------------------------------------------
    //
    // Everything above proves the policy against certificates this file invented. These prove it
    // against the shape an actual bridge presents: an EC key, a multi-component subject, and a
    // bridge id in a different case from the one discovery reports.

    [Fact]
    public void A_certificate_shaped_like_a_real_bridge_is_trusted()
    {
        // Observed on a live bridge: subject "C=NL, O=Philips Hue, CN=001788FFFE2A6682",
        // issuer "C=NL, O=Philips Hue, CN=root-bridge", ECDSA throughout.
        using var root = TestCertificates.CreateEcRoot("root-bridge");
        using var leaf = TestCertificates.CreateBridgeLeaf(root, "001788FFFE2A6682");
        var validator = new BridgeCertificateValidator([root], verificationTimeUtc: Now);

        Assert.Equal(BridgeTrust.Trusted, validator.Evaluate(leaf, "001788FFFE2A6682"));
    }

    [Fact]
    public void A_real_shaped_certificate_matches_the_lower_case_id_discovery_reports()
    {
        // The bridge names itself in upper case; https://discovery.meethue.com/ reports the same
        // bridge in lower case. A bridge added via discovery therefore arrives here with an id
        // that never string-equals the certificate's own name.
        using var root = TestCertificates.CreateEcRoot("root-bridge");
        using var leaf = TestCertificates.CreateBridgeLeaf(root, "001788FFFE2A6682");
        var validator = new BridgeCertificateValidator([root], verificationTimeUtc: Now);

        Assert.Equal(BridgeTrust.Trusted, validator.Evaluate(leaf, "001788fffe2a6682"));
    }

    [Fact]
    public void The_bridge_id_is_read_from_the_common_name_not_the_rest_of_the_subject()
    {
        // The subject also contains "Philips Hue" and "NL". Anything that searched the subject
        // string rather than reading the CN would be satisfied by the wrong component.
        using var root = TestCertificates.CreateEcRoot("root-bridge");
        using var leaf = TestCertificates.CreateBridgeLeaf(root, "001788FFFE2A6682");
        var validator = new BridgeCertificateValidator([root], verificationTimeUtc: Now);

        Assert.Equal(BridgeTrust.WrongBridge, validator.Evaluate(leaf, "Philips Hue"));
    }

    // ---- Issuance through an intermediate ------------------------------------
    //
    // Signify issue bridge certificates directly from the root today, confirmed against real
    // hardware. These exist so that stays a fact about the current fleet rather than a requirement
    // this code silently imposes: the validator builds its own chain, so if it is not handed the
    // middle of a longer path it cannot construct one, and every bridge would fail at once.

    [Fact]
    public void A_leaf_issued_through_an_intermediate_is_trusted_when_the_intermediate_is_offered()
    {
        using var root = TestCertificates.CreateEcRoot("root-bridge");
        using var intermediate = TestCertificates.CreateIntermediate(root, "Hue Issuing CA 01");
        using var leaf = TestCertificates.CreateBridgeLeaf(intermediate, BridgeId);
        var validator = new BridgeCertificateValidator([root], verificationTimeUtc: Now);

        Assert.Equal(
            BridgeTrust.Trusted,
            validator.Evaluate(leaf, BridgeId, intermediates: [intermediate]));
    }

    [Fact]
    public void The_same_leaf_is_untrusted_when_the_intermediate_is_withheld()
    {
        // Documents the failure the parameter removes: the chain builder has no way to reach the
        // root, so this is an unactionable outage rather than a security decision. If this test ever
        // starts passing as Trusted, the chain is being completed from somewhere unintended.
        using var root = TestCertificates.CreateEcRoot("root-bridge");
        using var intermediate = TestCertificates.CreateIntermediate(root, "Hue Issuing CA 01");
        using var leaf = TestCertificates.CreateBridgeLeaf(intermediate, BridgeId);
        var validator = new BridgeCertificateValidator([root], verificationTimeUtc: Now);

        Assert.Equal(BridgeTrust.Untrusted, validator.Evaluate(leaf, BridgeId));
    }

    [Fact]
    public void An_offered_intermediate_from_an_untrusted_root_does_not_confer_trust()
    {
        // The security property that makes offering intermediates safe: ExtraStore supplies path
        // candidates, it does not grant trust. The path still has to terminate at a configured
        // anchor, so an attacker handing over their own chain gains nothing.
        using var trustedRoot = TestCertificates.CreateEcRoot("root-bridge");
        using var attackerRoot = TestCertificates.CreateEcRoot("root-bridge");
        using var attackerIntermediate = TestCertificates.CreateIntermediate(attackerRoot, "Hue Issuing CA 01");
        using var leaf = TestCertificates.CreateBridgeLeaf(attackerIntermediate, BridgeId);
        var validator = new BridgeCertificateValidator([trustedRoot], verificationTimeUtc: Now);

        Assert.Equal(
            BridgeTrust.Untrusted,
            validator.Evaluate(leaf, BridgeId, intermediates: [attackerIntermediate, attackerRoot]));
    }

    [Fact]
    public void First_contact_identifies_a_bridge_issued_through_an_intermediate()
    {
        using var root = TestCertificates.CreateEcRoot("root-bridge");
        using var intermediate = TestCertificates.CreateIntermediate(root, "Hue Issuing CA 01");
        using var leaf = TestCertificates.CreateBridgeLeaf(intermediate, BridgeId);
        var validator = new BridgeCertificateValidator([root], verificationTimeUtc: Now);

        Assert.Equal(BridgeId, validator.IdentifyGenuineBridge(leaf, intermediates: [intermediate]));
        Assert.Null(validator.IdentifyGenuineBridge(leaf));
    }

    // ---- The two-root bundle -------------------------------------------------

    [Fact]
    public void A_bridge_is_trusted_under_either_root_in_the_bundle()
    {
        // Signify's successor CA exists precisely so bridges can start presenting it later. Both
        // roots have to work now, or the switch becomes a silent outage.
        using var activeRoot = TestCertificates.CreateEcRoot("root-bridge");
        using var successorRoot = TestCertificates.CreateEcRoot("Hue Root CA 01");
        using var underActive = TestCertificates.CreateBridgeLeaf(activeRoot, "001788FFFE2A6682");
        using var underSuccessor = TestCertificates.CreateBridgeLeaf(successorRoot, "001788FFFE2A6682");

        var validator = new BridgeCertificateValidator(
            [activeRoot, successorRoot], verificationTimeUtc: Now);

        Assert.Equal(BridgeTrust.Trusted, validator.Evaluate(underActive, "001788FFFE2A6682"));
        Assert.Equal(BridgeTrust.Trusted, validator.Evaluate(underSuccessor, "001788FFFE2A6682"));
    }
}

/// <summary>
/// The shipped root bundle itself. These do not test logic; they pin the certificate data against
/// a bad paste or a truncated literal, which would otherwise surface as every bridge connection
/// failing at runtime with nothing in the build to have caught it.
/// </summary>
public class HueRootCertificatesTests
{
    [Fact]
    public void Both_published_roots_are_present_and_parse()
    {
        var roots = HueRootCertificates.Load();

        Assert.Equal(2, roots.Length);
        Assert.All(roots, r => Assert.NotNull(r.SubjectName.Name));
    }

    [Fact]
    public void The_bundle_carries_the_active_root_and_its_published_successor()
    {
        var subjects = HueRootCertificates.Load()
            .Select(r => r.GetNameInfo(X509NameType.SimpleName, forIssuer: false))
            .ToArray();

        Assert.Contains("root-bridge", subjects);
        Assert.Contains("Hue Root CA 01", subjects);
    }

    [Fact]
    public void Both_roots_are_self_issued_certificate_authorities()
    {
        foreach (var root in HueRootCertificates.Load())
        {
            Assert.Equal(root.SubjectName.Name, root.IssuerName.Name);

            var basicConstraints = root.Extensions
                .OfType<X509BasicConstraintsExtension>()
                .Single();
            Assert.True(basicConstraints.CertificateAuthority);
        }
    }

    [Fact]
    public void Neither_root_has_expired()
    {
        // A shipped anchor that has quietly gone out of date takes every connection with it.
        foreach (var root in HueRootCertificates.Load())
            Assert.True(
                DateTime.UtcNow < root.NotAfter.ToUniversalTime(),
                $"{root.Subject} expired on {root.NotAfter:u}");
    }

    [Fact]
    public void A_bridge_certificate_issued_by_neither_shipped_root_is_untrusted()
    {
        // Guards the bundle being wired up at all: an impostor root must not validate against it.
        using var impostorRoot = TestCertificates.CreateEcRoot("root-bridge");
        using var leaf = TestCertificates.CreateBridgeLeaf(impostorRoot, "001788FFFE2A6682");
        var validator = new BridgeCertificateValidator(HueRootCertificates.Load());

        Assert.Equal(BridgeTrust.Untrusted, validator.Evaluate(leaf, "001788FFFE2A6682"));
    }
}
