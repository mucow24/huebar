using System.Security.Cryptography.X509Certificates;

namespace HueBar.Core;

/// <summary>
/// Signify's private root CAs for Hue bridges, inlined as PEM.
///
/// <para>Two, not one: an active root (<c>CN=root-bridge</c>, in use since 2017) and a successor
/// (<c>CN=Hue Root CA 01</c>) Signify has published but not yet switched to. Trusting only the
/// active one produces an app that works perfectly until the day a bridge starts presenting the
/// other, and then fails with a certificate error no user can act on. Both are trusted from the
/// start; that is the entire reason this is a bundle.</para>
///
/// <para>Inlined rather than shipped as a .pem file for the same reason the room icon artwork is:
/// this app is unpackaged, and any loose asset has to survive <c>dotnet publish</c> — the pipeline
/// that already dropped <c>HueBar.pri</c> silently. A certificate that fails to load at runtime
/// takes every bridge connection with it, so there is nothing to lose on the way out.</para>
/// </summary>
public static class HueRootCertificates
{
    /// <summary>The currently active root. Subject and issuer <c>C=NL, O=Philips Hue,
    /// CN=root-bridge</c>; ECDSA P-256; valid 2017-01-01 to 2038-01-19.</summary>
    private const string RootBridgePem = """
        -----BEGIN CERTIFICATE-----
        MIICMjCCAdigAwIBAgIUO7FSLbaxikuXAljzVaurLXWmFw4wCgYIKoZIzj0EAwIw
        OTELMAkGA1UEBhMCTkwxFDASBgNVBAoMC1BoaWxpcHMgSHVlMRQwEgYDVQQDDAty
        b290LWJyaWRnZTAiGA8yMDE3MDEwMTAwMDAwMFoYDzIwMzgwMTE5MDMxNDA3WjA5
        MQswCQYDVQQGEwJOTDEUMBIGA1UECgwLUGhpbGlwcyBIdWUxFDASBgNVBAMMC3Jv
        b3QtYnJpZGdlMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjNw2tx2AplOf9x86
        aTdvEcL1FU65QDxziKvBpW9XXSIcibAeQiKxegpq8Exbr9v6LBnYbna2VcaK0G22
        jOKkTqOBuTCBtjAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBhjAdBgNV
        HQ4EFgQUZ2ONTFrDT6o8ItRnKfqWKnHFGmQwdAYDVR0jBG0wa4AUZ2ONTFrDT6o8
        ItRnKfqWKnHFGmShPaQ7MDkxCzAJBgNVBAYTAk5MMRQwEgYDVQQKDAtQaGlsaXBz
        IEh1ZTEUMBIGA1UEAwwLcm9vdC1icmlkZ2WCFDuxUi22sYpLlwJY81Wrqy11phcO
        MAoGCCqGSM49BAMCA0gAMEUCIEBYYEOsa07TH7E5MJnGw557lVkORgit2Rm1h3B2
        sFgDAiEA1Fj/C3AN5psFMjo0//mrQebo0eKd3aWRx+pQY08mk48=
        -----END CERTIFICATE-----
        """;

    /// <summary>The published successor. Subject and issuer <c>C=NL, O=Signify Hue, CN=Hue Root
    /// CA 01</c>; ECDSA P-256; valid 2025-02-25 to 2050-12-31.</summary>
    private const string HueRootCa01Pem = """
        -----BEGIN CERTIFICATE-----
        MIIBzDCCAXOgAwIBAgICEAAwCgYIKoZIzj0EAwIwPDELMAkGA1UEBhMCTkwxFDAS
        BgNVBAoMC1NpZ25pZnkgSHVlMRcwFQYDVQQDDA5IdWUgUm9vdCBDQSAwMTAgFw0y
        NTAyMjUwMDAwMDBaGA8yMDUwMTIzMTIzNTk1OVowPDELMAkGA1UEBhMCTkwxFDAS
        BgNVBAoMC1NpZ25pZnkgSHVlMRcwFQYDVQQDDA5IdWUgUm9vdCBDQSAwMTBZMBMG
        ByqGSM49AgEGCCqGSM49AwEHA0IABFfOO0jfSAUXGQ9kjEDzyBrcMQ3ItyA5krE+
        cyvb1Y3xFti7KlAad8UOnAx0FBLn7HZrlmIwm1QnX0fK3LPM13mjYzBhMB0GA1Ud
        DgQWBBTF1pSpsCASX/z0VHLigxU2CAaqoTAfBgNVHSMEGDAWgBTF1pSpsCASX/z0
        VHLigxU2CAaqoTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAKBggq
        hkjOPQQDAgNHADBEAiAk7duT+IHbOGO4UUuGLAEpyYejGZK9Z7V9oSfnvuQ5BQIg
        IYSgwwxHXm73/JgcU9lAM6c8Bmu3UE3kBIUwBs1qXFw=
        -----END CERTIFICATE-----
        """;

    /// <summary>
    /// A fresh copy of the bundle. Fresh because <see cref="X509Certificate2"/> is disposable and
    /// holds unmanaged state: handing every caller the same cached instances invites one of them to
    /// dispose it out from under the others, which surfaces as intermittent connection failures
    /// rather than as anything that looks like a lifetime bug.
    /// </summary>
    public static X509Certificate2[] Load() =>
    [
        X509Certificate2.CreateFromPem(RootBridgePem),
        X509Certificate2.CreateFromPem(HueRootCa01Pem),
    ];
}
