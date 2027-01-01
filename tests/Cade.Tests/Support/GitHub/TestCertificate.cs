using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Cade.Tests.Support.GitHub;

// Made for one test and valid for an hour. A program trusts it when SSL_CERT_FILE names the file.
internal sealed class TestCertificate : IDisposable
{
    private readonly TempDir _dir = new();

    private TestCertificate(X509Certificate2 value)
    {
        Value = value;
        PemFile = Path.Combine(_dir.Path, "github.pem");
        File.WriteAllText(PemFile, value.ExportCertificatePem());
    }

    public X509Certificate2 Value { get; }

    public string PemFile { get; }

    public static TestCertificate Create()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=GitHub stand-in", key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        var now = DateTimeOffset.UtcNow;
        return new TestCertificate(request.CreateSelfSigned(now.AddMinutes(-5), now.AddHours(1)));
    }

    public void Dispose()
    {
        Value.Dispose();
        _dir.Dispose();
    }
}
