using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Vedetta.Server.Data;
using Vedetta.Server.Services;

namespace Vedetta.Server.Components.Account;

/// <summary>Endpoint di account fuori da Blazor: il logout è un POST con token antiforgery.</summary>
public static class AccountEndpoints
{
    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/account/logout", LogoutAsync);
        return endpoints;
    }

    private static async Task<IResult> LogoutAsync(
        HttpContext context,
        IAntiforgery antiforgery,
        SignInManager<ApplicationUser> signInManager,
        AuditLogger audit)
    {
        // Nessun parametro di form: la validazione antiforgery va chiamata esplicitamente.
        try
        {
            await antiforgery.ValidateRequestAsync(context);
        }
        catch (AntiforgeryValidationException)
        {
            return Results.BadRequest();
        }

        var identity = context.User.Identity;
        var userName = identity is { IsAuthenticated: true } ? identity.Name : null;

        await signInManager.SignOutAsync();
        if (userName is not null)
        {
            await audit.WriteAsync(AuditActions.Logout, userName);
        }

        return Results.Redirect("/account/login");
    }
}
