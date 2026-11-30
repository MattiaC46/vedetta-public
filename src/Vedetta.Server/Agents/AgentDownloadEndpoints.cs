using Vedetta.Server.Identity;

namespace Vedetta.Server.Agents;

/// <summary>
/// Download dalla dashboard dello script di installazione dell'agent (deploy/agent/Install-VedettaAgent.ps1),
/// incorporato nell'assembly del server: è sempre la versione del commit da cui è stato compilato il server.
/// Solo per gli Admin. Il percorso non ha estensione, così vale anche l'obbligo della 2FA.
/// </summary>
public static class AgentDownloadEndpoints
{
    public const string InstallScriptPath = "/admin/enrollment/install-script";
    public const string InstallScriptResource = "Install-VedettaAgent.ps1";

    public static IEndpointRouteBuilder MapAgentDownloads(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(InstallScriptPath, DownloadInstallScript)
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
}
