using Microsoft.AspNetCore.Identity;
using Vedetta.Server.Data;
using Vedetta.Server.Services;

namespace Vedetta.Server.Security;

/// <summary>
/// Con la 2FA resa obbligatoria da un Admin, chi non l'ha ancora configurata viene portato alla
/// pagina di configurazione. Restano libere le pagine /account/* (configurazione 2FA, logout, …) e i file statici.
/// </summary>
public sealed class TwoFactorEnforcementMiddleware(RequestDelegate next)
{
    public const string SetupPath = "/account/two-factor";

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated == true
            && HttpMethods.IsGet(context.Request.Method)
            && !IsExempt(context.Request.Path))
        {
            // Servizi risolti solo qui: le richieste anonime non toccano il database.
            var settings = context.RequestServices.GetRequiredService<SettingsService>();
            if (await settings.GetRequireTwoFactorAsync(context.RequestAborted))
            {
                var users = context.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
                var user = await users.GetUserAsync(context.User);
                if (user is not null && !await users.GetTwoFactorEnabledAsync(user))
                {
                    context.Response.Redirect(SetupPath + "?obbligatoria=1");
                    return;
                }
            }
        }

        await next(context);
    }

    private static bool IsExempt(PathString path) =>
        path.StartsWithSegments("/account")
        || path.StartsWithSegments("/setup")
        || path.StartsWithSegments("/error")
        || path.StartsWithSegments("/health")
        || path.StartsWithSegments("/_framework")
        || path.StartsWithSegments("/_blazor")
        || path.StartsWithSegments("/_content")
        || Path.HasExtension(path.Value);
}
