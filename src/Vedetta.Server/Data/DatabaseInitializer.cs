using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Vedetta.Server.Identity;

namespace Vedetta.Server.Data;

/// <summary>All'avvio: applica le migrazioni e crea i ruoli mancanti.</summary>
public static class DatabaseInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<VedettaDbContext>();
        logger.LogInformation("Applicazione delle migrazioni del database");
        await db.Database.MigrateAsync(cancellationToken);

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in AppRoles.All)
        {
            if (await roleManager.RoleExistsAsync(role))
            {
                continue;
            }

            var result = await roleManager.CreateAsync(new IdentityRole(role));
            if (!result.Succeeded)
            {
                var errors = string.Join("; ", result.Errors.Select(e => e.Description));
                throw new InvalidOperationException($"Impossibile creare il ruolo {role}: {errors}");
            }

            logger.LogInformation("Creato il ruolo {Role}", role);
        }
    }
}
