using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Vedetta.Agent.Core.Security;

namespace Vedetta.Agent.Tests;

public class SecurityTests
{
    private const string Sha256Of123 = "039058C6F2C0CB492C533B0A4D14EF77CC0F78ABCCCED5287D84A1A2011CFB81";

    [Fact]
    public void Thumbprint_is_normalized_from_openssl_and_windows_formats()
    {
        Assert.Equal("ABCDEF01", CertificatePinning.Normalize("ab:cd:ef:01"));
        Assert.Equal("ABCDEF01", CertificatePinning.Normalize("\u200Eab cd ef 01 "));
        Assert.Equal("ABCDEF01", CertificatePinning.Normalize("AB-CD-EF-01"));
        Assert.Null(CertificatePinning.Normalize("  "));
        Assert.Null(CertificatePinning.Normalize(null));
    }

    [Fact]
    public void Only_64_hex_characters_are_a_valid_sha256()
    {
        Assert.True(CertificatePinning.IsValidSha256(Sha256Of123));
        Assert.False(CertificatePinning.IsValidSha256(Sha256Of123[..40]));
        Assert.False(CertificatePinning.IsValidSha256(CertificatePinning.Normalize(Sha256Of123[..63] + "Z")));
    }

    [Fact]
    public void Matches_compares_the_sha256_of_the_certificate()
    {
        var data = new byte[] { 1, 2, 3 };

        Assert.Equal(Sha256Of123, CertificatePinning.Sha256Hex(data));
        Assert.True(CertificatePinning.Matches(data, Sha256Of123.ToLowerInvariant()));
        Assert.False(CertificatePinning.Matches(new byte[] { 1, 2, 4 }, Sha256Of123));
        Assert.False(CertificatePinning.Matches(data, null));
    }

    [Fact]
    public void Ip_addresses_are_read_from_subject_alternative_name()
    {
        var builder = new SubjectAlternativeNameBuilder();
        builder.AddDnsName("vedetta.local");
        builder.AddIpAddress(IPAddress.Parse("192.168.1.50"));
        builder.AddIpAddress(IPAddress.Parse("fd00::1"));
        var extension = builder.Build();

        var addresses = SubjectAltName.GetIpAddresses(extension.RawData);

        Assert.Equal(2, addresses.Count);
        Assert.True(SubjectAltName.ContainsIp(extension.RawData, "192.168.1.50"));
        Assert.True(SubjectAltName.ContainsIp(extension.RawData, "[fd00::1]"));
        Assert.False(SubjectAltName.ContainsIp(extension.RawData, "192.168.1.51"));
        Assert.False(SubjectAltName.ContainsIp(extension.RawData, "vedetta.local"));
        Assert.Empty(SubjectAltName.GetIpAddresses(new byte[] { 0x30, 0x05, 0x87 }));
    }

    [Fact]
    public void Pem_certificate_is_converted_to_der_and_pinned()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Caddy Local Authority - Test Root", key, HashAlgorithmName.SHA256);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        var pem = "risposta di prova\n" + certificate.ExportCertificatePem() + "\n";

        var der = PemCertificate.ToDer(pem);

        Assert.NotNull(der);
        Assert.Equal(certificate.RawData, der);
        Assert.True(CertificatePinning.Matches(der!, Convert.ToHexString(SHA256.HashData(certificate.RawData))));
    }

    [Fact]
    public void Invalid_pem_returns_null()
    {
        Assert.Null(PemCertificate.ToDer("<html>pagina di errore</html>"));
        Assert.Null(PemCertificate.ToDer("-----BEGIN CERTIFICATE-----\n@@@\n-----END CERTIFICATE-----"));
        Assert.Null(PemCertificate.ToDer(Encoding.UTF8.GetString(new byte[0])));
    }
}
