using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Vedetta.Agent.Core.Logging;
using Vedetta.Agent.Core.Security;
using Vedetta.Agent.Core.Settings;
using Vedetta.Contracts;

namespace Vedetta.Agent.Transport;

/// <summary>
/// Gestore HTTP verso il server. Con CertThumbprint: pinning sulla CA radice di Caddy (D-13, D-16),
/// senza: normale validazione di Windows.
/// </summary>
internal static class PinnedHandlerFactory
{
    public const string RootFileName = "server-root.cer";

    public static HttpMessageHandler Create(LocalSettings settings, string dataDirectory, IAgentLog log)
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            UseProxy = true,
        };

        if (settings.CertThumbprint == null)
        {
            return handler;
        }

        try
        {
            var root = LoadOrDownloadRoot(new Uri(settings.ServerUrl!), settings.CertThumbprint, dataDirectory, log);
            var validator = new PinnedServerValidator(root, settings.CertThumbprint, log);
            handler.ServerCertificateCustomValidationCallback = validator.Validate;
            return handler;
        }
        catch
        {
            handler.Dispose();
            throw;
        }
    }

    /// <summary>
    /// La radice di Caddy non viene inviata durante la connessione TLS: l'agent la scarica da
    /// https://IP/vedetta-root.crt e la accetta solo se la sua impronta coincide con CertThumbprint.
    /// Il canale di download non conta: conta l'impronta, che arriva dalla GPO.
    /// </summary>
    private static X509Certificate2 LoadOrDownloadRoot(Uri serverUrl, string pin, string dataDirectory, IAgentLog log)
    {
        var file = Path.Combine(dataDirectory, RootFileName);
        if (File.Exists(file))
        {
            var saved = File.ReadAllBytes(file);
            if (CertificatePinning.Matches(saved, pin))
            {
                return new X509Certificate2(saved);
            }

            log.Warn("Il certificato radice salvato non corrisponde a CertThumbprint: lo scarico di nuovo");
        }

        var url = new Uri(serverUrl, ApiRoutes.RootCertificate);
        string pem;
        using (var download = new HttpClientHandler { ServerCertificateCustomValidationCallback = (request, certificate, chain, errors) => true })
        using (var client = new HttpClient(download) { Timeout = TimeSpan.FromSeconds(30) })
        {
            pem = client.GetStringAsync(url).GetAwaiter().GetResult();
        }

        var der = PemCertificate.ToDer(pem);
        if (der == null)
        {
            throw new InvalidOperationException("La risposta di " + url + " non è un certificato PEM: controllare il Caddyfile del server.");
        }

        if (!CertificatePinning.Matches(der, pin))
        {
            throw new InvalidOperationException("Il certificato radice di " + url + " ha impronta " + CertificatePinning.Sha256Hex(der)
                + ", diversa da CertThumbprint: connessione rifiutata.");
        }

        File.WriteAllBytes(file, der);
        log.Info("Certificato radice del server scaricato e verificato con CertThumbprint");
        return new X509Certificate2(der);
    }
}

internal sealed class PinnedServerValidator
{
    private readonly X509Certificate2 _root;
    private readonly string _pin;
    private readonly IAgentLog _log;
    private string? _lastProblem;

    public PinnedServerValidator(X509Certificate2 root, string pin, IAgentLog log)
    {
        _root = root;
        _pin = pin;
        _log = log;
    }

    public bool Validate(HttpRequestMessage request, X509Certificate2 certificate, X509Chain chain, SslPolicyErrors errors)
    {
        var problem = Check(request, certificate, chain, errors);
        if (problem != null && problem != _lastProblem)
        {
            _log.Error("Certificato del server rifiutato: " + problem);
        }

        _lastProblem = problem;
        return problem == null;
    }

    private string? Check(HttpRequestMessage request, X509Certificate2 certificate, X509Chain chain, SslPolicyErrors errors)
    {
        if (certificate == null || (errors & SslPolicyErrors.RemoteCertificateNotAvailable) != 0)
        {
            return "nessun certificato presentato";
        }

        if ((errors & SslPolicyErrors.RemoteCertificateNameMismatch) != 0)
        {
            var host = request.RequestUri?.Host ?? string.Empty;
            var san = certificate.Extensions[SubjectAltName.Oid];
            if (san == null || !SubjectAltName.ContainsIp(san.RawData, host))
            {
                return "il certificato non è valido per l'indirizzo " + host;
            }
        }

        using (var own = new X509Chain())
        {
            own.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            own.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority;
            own.ChainPolicy.ExtraStore.Add(_root);
            if (chain != null)
            {
                foreach (var element in chain.ChainElements)
                {
                    own.ChainPolicy.ExtraStore.Add(element.Certificate);
                }
            }

            own.Build(certificate);
            if (own.ChainElements.Count == 0)
            {
                return "catena vuota";
            }

            var last = own.ChainElements[own.ChainElements.Count - 1].Certificate;
            if (!CertificatePinning.Matches(last.RawData, _pin))
            {
                return "la catena non termina con la CA radice indicata da CertThumbprint";
            }

            foreach (var status in own.ChainStatus)
            {
                if (status.Status != X509ChainStatusFlags.NoError
                    && status.Status != X509ChainStatusFlags.UntrustedRoot
                    && status.Status != X509ChainStatusFlags.RevocationStatusUnknown
                    && status.Status != X509ChainStatusFlags.OfflineRevocation)
                {
                    return "catena non valida (" + status.Status + ": " + status.StatusInformation?.Trim() + ")";
                }
            }
        }

        return null;
    }
}
