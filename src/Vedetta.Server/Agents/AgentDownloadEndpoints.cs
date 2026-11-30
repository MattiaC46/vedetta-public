using Vedetta.Server.Identity;

namespace Vedetta.Server.Agents;

/// <summary>
/// Download dalla dashboard dello script di installazione dell'agent (deploy/agent/Install-VedettaAgent.ps1,
/// incorporato nell'assembly del server) e del pacchetto completo in zip (<see cref="AgentPackage"/>):
/// sempre della versione del commit da cui è stato compilato il server.
/// Solo per gli Admin. I percorsi non hanno estensione, così vale anche l'obbligo della 2FA.
/// </summary>
public static class AgentDownloadEndpoints
{
    public const string InstallScriptPath = "/admin/enrollment/install-script";
    public const string InstallScriptResource = "Install-VedettaAgent.ps1";
    public const string PackagePath = "/admin/enrollment/agent-package";

    public static IEndpointRouteBuilder MapAgentDownloads(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(InstallScriptPath, DownloadInstallScript)
            .RequireAuthorization(policy => policy.RequireRole(AppRoles.Admin));
        endpoints.MapGet(PackagePath, DownloadPackage)
            .RequireAuthorization(policy => policy.RequireRole(AppRoles.Admin));
        return endpoints;
    }

    private static IResult DownloadInstallScript()
    {
        var stream = typeof(AgentDownloadEndpoints).Assembly.GetManifestResourceStream(InstallScriptResource);
        return stream is null
            ? Results.NotFound()
            // Byte identici al file del repository: la codifica conta per PowerShell 5.1.
            : Results.File(stream, "application/octet-stream", InstallScriptResource);
    }

    private static IResult DownloadPackage(AgentPackage package) =>
        package.IsAvailable
            ? Results.File(package.GetZip(), "application/zip", package.FileName)
            : Results.NotFound();
}
