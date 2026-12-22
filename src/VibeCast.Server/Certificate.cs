using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace VibeCast.Server;

/// <summary>The certificate this server makes for itself once, by which every VibeCast knows it again.</summary>
internal static class Certificate
{
    public static X509Certificate2 Load(string folder)
    {
        var path = Path.Combine(folder, "certificate.pfx");
        if (!File.Exists(path))
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var ask = new CertificateRequest("CN=VibeCast server", key, HashAlgorithmName.SHA256);
            using var made = ask.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(50));
            Store.WriteWhole(path, made.Export(X509ContentType.Pkcs12));
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        return X509CertificateLoader.LoadPkcs12FromFile(path, null);
    }
}
