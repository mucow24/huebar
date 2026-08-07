using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace HueBar.Tests;

/// <summary>
/// Builds throwaway certificate chains in memory so bridge-certificate validation can be tested
/// without a bridge, without a network, and without touching the machine's trust store.
///
/// <para>A Hue bridge presents a leaf whose common name is the bridge id, issued either by
/// Signify's private CA (newer bridges) or by itself (older gen-2 bridges). Both shapes are
/// reproducible here, which is what lets the validator's accept/reject decisions be pinned as
/// ordinary unit tests.</para>
/// </summary>
internal static class TestCertificates
{
    private static readonly DateTimeOffset NotBefore = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset NotAfter = new(2040, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The distinguished name a real bridge presents, as observed on an actual Hue bridge:
    /// <c>C=NL, O=Philips Hue, CN=001788FFFE2A6682</c>. Tests build this exact shape rather than a
    /// bare <c>CN=</c> so that pulling the bridge id back out of it is exercised against a
    /// multi-component DN, which is where naive subject-string parsing goes wrong.
    /// </summary>
    public static string BridgeSubject(string bridgeId) => $"C=NL, O=Philips Hue, CN={bridgeId}";

    /// <summary>A CA certificate, complete with private key so it can issue leaves.</summary>
    public static X509Certificate2 CreateRoot(string commonName = "Test Signify Root CA")
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(
            $"CN={commonName}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        // certificateAuthority: true is what lets this cert appear as a chain root rather than
        // being rejected as an end-entity masquerading as an issuer.
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        // Windows links a chain through key identifiers. A CA without one is not a shape any real
        // authority issues, and building a path to it fails in ways that look like a code bug.
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));

        return request.CreateSelfSigned(NotBefore, NotAfter);
    }

    /// <summary>A leaf issued by <paramref name="issuer"/>, named as a bridge would name itself.</summary>
    public static X509Certificate2 CreateLeaf(
        X509Certificate2 issuer,
        string commonName,
        DateTimeOffset? notBefore = null,
        DateTimeOffset? notAfter = null)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(
            $"CN={commonName}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(
            X509AuthorityKeyIdentifierExtension.CreateFromCertificate(
                issuer, includeKeyIdentifier: true, includeIssuerAndSerial: false));

        // A serial number is required and must differ per leaf; the value itself is irrelevant here.
        var serial = new byte[8];
        RandomNumberGenerator.Fill(serial);

        var certificate = request.Create(
            issuer, notBefore ?? NotBefore, notAfter ?? NotAfter, serial);

        // Create() returns a public-only cert. Tests that stand up a TLS listener need the key.
        return certificate.CopyWithPrivateKey(key);
    }

    /// <summary>
    /// An elliptic-curve CA, matching the real Hue roots — both of Signify's are ECDSA P-256, not
    /// RSA. Chain building does not care, but the production path signs and verifies against EC
    /// keys, so at least one test chain should too rather than proving the logic only for a key
    /// type no bridge uses.
    /// </summary>
    public static X509Certificate2 CreateEcRoot(string commonName = "Test Hue Root CA")
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={commonName}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        return request.CreateSelfSigned(NotBefore, NotAfter);
    }

    /// <summary>
    /// A subordinate CA under <paramref name="issuer"/>, able to issue leaves of its own. Signify
    /// does not currently use one — bridges are signed directly by the root — which is precisely why
    /// it is worth having a test that says what happens if they start.
    /// </summary>
    public static X509Certificate2 CreateIntermediate(X509Certificate2 issuer, string commonName)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={commonName}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        request.CertificateExtensions.Add(
            X509AuthorityKeyIdentifierExtension.CreateFromCertificate(
                issuer, includeKeyIdentifier: true, includeIssuerAndSerial: false));

        var serial = new byte[8];
        RandomNumberGenerator.Fill(serial);

        var certificate = request.Create(issuer, NotBefore, NotAfter, serial);
        return certificate.CopyWithPrivateKey(key);
    }

    /// <summary>
    /// A leaf shaped exactly like a real bridge's: elliptic-curve key, full
    /// <c>C=NL, O=Philips Hue, CN=&lt;bridge id&gt;</c> subject, issued by <paramref name="issuer"/>.
    /// </summary>
    public static X509Certificate2 CreateBridgeLeaf(X509Certificate2 issuer, string bridgeId)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(
            BridgeSubject(bridgeId), key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(
            X509AuthorityKeyIdentifierExtension.CreateFromCertificate(
                issuer, includeKeyIdentifier: true, includeIssuerAndSerial: false));

        var serial = new byte[8];
        RandomNumberGenerator.Fill(serial);

        var certificate = request.Create(issuer, NotBefore, NotAfter, serial);
        return certificate.CopyWithPrivateKey(key);
    }

    /// <summary>A self-issued leaf — the shape older bridges present, where subject == issuer.</summary>
    public static X509Certificate2 CreateSelfSignedLeaf(string commonName)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(
            $"CN={commonName}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        return request.CreateSelfSigned(NotBefore, NotAfter);
    }
}

/// <summary>
/// Proves the synthesis above produces chains that <see cref="X509Chain"/> actually accepts and
/// rejects as intended. This is infrastructure for the real validator tests: if these fail, every
/// conclusion drawn from those tests is worthless, so they are asserted directly rather than
/// assumed.
/// </summary>
public class TestCertificateInfrastructureTests
{
    private static X509Chain ChainTrusting(X509Certificate2 root)
    {
        var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(root);
        // These certificates carry no CRL/OCSP endpoints, and CI has no network; without this the
        // build fails on revocation-unknown rather than on the property under test.
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationTime = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        return chain;
    }

    [Fact]
    public void A_leaf_chains_to_the_root_that_issued_it()
    {
        using var root = TestCertificates.CreateRoot();
        using var leaf = TestCertificates.CreateLeaf(root, "001788fffe123456");
        using var chain = ChainTrusting(root);

        Assert.True(chain.Build(leaf), DescribeFailure(chain));
    }

    [Fact]
    public void A_leaf_does_not_chain_to_an_unrelated_root()
    {
        using var issuingRoot = TestCertificates.CreateRoot("Issuer");
        using var otherRoot = TestCertificates.CreateRoot("Somebody Else");
        using var leaf = TestCertificates.CreateLeaf(issuingRoot, "001788fffe123456");
        using var chain = ChainTrusting(otherRoot);

        Assert.False(chain.Build(leaf));
    }

    [Fact]
    public void A_self_issued_leaf_does_not_chain_to_the_root()
    {
        using var root = TestCertificates.CreateRoot();
        using var leaf = TestCertificates.CreateSelfSignedLeaf("001788fffe123456");
        using var chain = ChainTrusting(root);

        Assert.False(chain.Build(leaf));
    }

    [Fact]
    public void An_expired_leaf_fails_to_build()
    {
        using var root = TestCertificates.CreateRoot();
        using var leaf = TestCertificates.CreateLeaf(
            root,
            "001788fffe123456",
            notBefore: new DateTimeOffset(2021, 1, 1, 0, 0, 0, TimeSpan.Zero),
            notAfter: new DateTimeOffset(2022, 1, 1, 0, 0, 0, TimeSpan.Zero));
        using var chain = ChainTrusting(root);

        // VerificationTime is 2030, well past this leaf's expiry.
        Assert.False(chain.Build(leaf));
    }

    [Fact]
    public void A_leaf_carries_its_private_key_so_it_can_terminate_a_tls_connection()
    {
        using var root = TestCertificates.CreateRoot();
        using var leaf = TestCertificates.CreateLeaf(root, "001788fffe123456");

        Assert.True(leaf.HasPrivateKey);
    }

    private static string DescribeFailure(X509Chain chain) =>
        "chain.Build failed: " + string.Join(
            ", ", chain.ChainStatus.Select(s => $"{s.Status} ({s.StatusInformation.Trim()})"));
}
