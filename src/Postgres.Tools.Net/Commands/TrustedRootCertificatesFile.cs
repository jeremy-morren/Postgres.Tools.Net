using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Postgres.Tools.Net.Commands;

/// <summary>
/// A temporary file with the root certificates that this computer trusts, for the PostgreSQL tools
/// </summary>
/// <remarks>
/// When verifying the server certificate, Npgsql uses the certificates that the computer trusts by default.
/// The PostgreSQL tools instead require a file. Their <c>sslrootcert=system</c> option isn't an alternative:
/// it doesn't use the certificate store on Windows, and doesn't support <c>verify-ca</c>.
/// </remarks>
internal sealed class TrustedRootCertificatesFile : IDisposable
{
    public string Path { get; }

    private TrustedRootCertificatesFile(string path) => Path = path;

    /// <summary>
    /// Creates the file, if the connection string requires it
    /// </summary>
    public static TrustedRootCertificatesFile? Create(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        if (builder.SslMode is not (SslMode.VerifyCA or SslMode.VerifyFull) || !string.IsNullOrEmpty(builder.RootCertificate))
            return null;

        var file = new TrustedRootCertificatesFile(System.IO.Path.GetTempFileName());
        try
        {
            File.WriteAllText(file.Path, GetCertificates());
            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    private static string GetCertificates()
    {
        var thumbprints = new HashSet<string>();
        var pem = new StringBuilder();
        foreach (var location in new[] { StoreLocation.LocalMachine, StoreLocation.CurrentUser })
        {
            using var store = new X509Store(StoreName.Root, location);
            try
            {
                store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
            }
            catch (CryptographicException)
            {
                continue; // The store doesn't exist
            }

            foreach (var certificate in store.Certificates)
            {
                using (certificate)
                {
                    if (thumbprints.Add(certificate.Thumbprint))
                        pem.Append("-----BEGIN CERTIFICATE-----\n")
                            .Append(Convert.ToBase64String(certificate.RawData, Base64FormattingOptions.InsertLineBreaks))
                            .Append("\n-----END CERTIFICATE-----\n");
                }
            }
        }
        return pem.ToString();
    }

    public void Dispose() => File.Delete(Path);
}
