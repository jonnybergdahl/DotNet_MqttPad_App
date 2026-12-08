using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Bergdahl.MqttPad.Core.Profiles;
using MQTTnet;
using MQTTnet.Formatter;

namespace Bergdahl.MqttPad.Core.Connection;

/// <summary>Turns a <see cref="ServerProfile"/> into MQTTnet client options.</summary>
public static class MqttOptionsFactory
{
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);

    /// <param name="profile">The profile to connect with.</param>
    /// <param name="password">The password to use; overrides the profile's own when not null.</param>
    public static MqttClientOptions Create(ServerProfile profile, string? password = null)
    {
        var builder = new MqttClientOptionsBuilder()
            .WithTcpServer(profile.Host.Trim(), profile.Port)
            .WithClientId(profile.ClientId)
            .WithProtocolVersion(profile.Protocol == MqttProtocol.V311 ? MqttProtocolVersion.V311 : MqttProtocolVersion.V500)
            .WithKeepAlivePeriod(TimeSpan.FromSeconds(profile.KeepAliveSeconds))
            .WithCleanSession()
            .WithTimeout(ConnectTimeout);

        if (profile.HasUsername)
        {
            builder.WithCredentials(profile.Username, password ?? profile.Password ?? "");
        }

        if (profile.UseTls)
        {
            builder.WithTlsOptions(tls => ConfigureTls(tls, profile));
        }

        return builder.Build();
    }

    private static void ConfigureTls(MqttClientTlsOptionsBuilder tls, ServerProfile profile)
    {
        tls.UseTls().WithTargetHost(profile.Host.Trim());

        if (profile.AllowUntrustedCertificates)
        {
            tls.WithAllowUntrustedCertificates()
                .WithIgnoreCertificateChainErrors()
                .WithIgnoreCertificateRevocationErrors()
                .WithCertificateValidationHandler(_ => true);
        }
        else if (!string.IsNullOrWhiteSpace(profile.CaCertificatePath))
        {
            var ca = LoadCertificate(profile.CaCertificatePath);
            tls.WithCertificateValidationHandler(args => ValidateWithCustomCa(args.Certificate, args.SslPolicyErrors, ca));
        }
    }

    /// <summary>Loads a certificate from a PEM or DER file.</summary>
    public static X509Certificate2 LoadCertificate(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var text = Encoding.ASCII.GetString(bytes);
        return text.Contains("-----BEGIN CERTIFICATE-----", StringComparison.Ordinal)
            ? X509Certificate2.CreateFromPem(text)
            : X509CertificateLoader.LoadCertificate(bytes);
    }

    // Trusts certificates issued by the profile's CA as well as the system's. The host name must still match.
    private static bool ValidateWithCustomCa(X509Certificate? certificate, SslPolicyErrors errors, X509Certificate2 ca)
    {
        if (errors == SslPolicyErrors.None)
        {
            return true;
        }

        if (certificate is null || errors.HasFlag(SslPolicyErrors.RemoteCertificateNameMismatch) || errors.HasFlag(SslPolicyErrors.RemoteCertificateNotAvailable))
        {
            return false;
        }

        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(ca);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        using var serverCertificate = new X509Certificate2(certificate);
        return chain.Build(serverCertificate);
    }
}
