using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Vedetta.Server.Data;

namespace Vedetta.Server.Identity;

/// <summary>Primo avvio: creazione del primo amministratore da /setup.</summary>
public interface ISetupService
{
    /// <summary>Vero finché non esiste alcun utente.</summary>
    Task<bool> IsSetupRequiredAsync(CancellationToken cancellationToken = default);

    /// <summary>Se non ci sono utenti, scrive nel log il codice di configurazione.</summary>
    Task LogSetupCodeIfNeededAsync(CancellationToken cancellationToken = default);

    Task<SetupResult> CreateFirstAdminAsync(string setupCode, string userName, string password, CancellationToken cancellationToken = default);
}

public sealed record SetupResult(bool Succeeded, IReadOnlyList<string> Errors)
{
    public static SetupResult Success { get; } = new(true, Array.Empty<string>());

    public static SetupResult Fail(params string[] errors) => new(false, errors);
}

/// <summary>Singleton: il codice di configurazione vive in memoria e cambia a ogni riavvio.</summary>
public sealed class SetupService(IServiceScopeFactory scopeFactory, ILogger<SetupService> logger) : ISetupService
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _codeLock = new();
    private string? _code;
    private volatile bool _completed;

    public async Task<bool> IsSetupRequiredAsync(CancellationToken cancellationToken = default)
    {
        if (_completed)
        {
            return false;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VedettaDbContext>();
        if (await db.Users.AnyAsync(cancellationToken))
        {
            _completed = true;
            return false;
        }

        return true;
    }

    public async Task LogSetupCodeIfNeededAsync(CancellationToken cancellationToken = default)
    {
        if (!await IsSetupRequiredAsync(cancellationToken))
        {
            return;
        }

        logger.LogWarning(
            "Nessun utente presente. Apri https://<IP>/setup e inserisci il codice di configurazione {SetupCode}. Il codice cambia a ogni riavvio finché la configurazione non è completata.",
            SetupCode.Format(GetOrCreateCode()));
    }

    public async Task<SetupResult> CreateFirstAdminAsync(string setupCode, string userName, string password, CancellationToken cancellationToken = default)
    {
        // Un solo tentativo alla volta: due richieste simultanee non possono creare due amministratori.
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!await IsSetupRequiredAsync(cancellationToken))
            {
                return SetupResult.Fail("La configurazione iniziale è già stata completata.");
            }

            if (!SetupCode.Matches(setupCode, GetOrCreateCode()))
            {
                logger.LogWarning("Tentativo di configurazione iniziale con un codice errato");
                return SetupResult.Fail("Codice di configurazione non valido. Lo trovi nel log del server (docker compose logs server).");
            }

            await using var scope = scopeFactory.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var user = new ApplicationUser { UserName = userName };
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded)
            {
                return SetupResult.Fail(created.Errors.Select(e => e.Description).ToArray());
            }

            var added = await users.AddToRoleAsync(user, AppRoles.Admin);
            if (!added.Succeeded)
            {
                await users.DeleteAsync(user);
                return SetupResult.Fail(added.Errors.Select(e => e.Description).ToArray());
            }

            _completed = true;
            lock (_codeLock)
            {
                _code = null;
            }

            logger.LogInformation("Configurazione iniziale completata: creato l'amministratore {UserName}", userName);
            return SetupResult.Success;
        }
        finally
        {
            _gate.Release();
        }
    }

    private string GetOrCreateCode()
    {
        lock (_codeLock)
        {
            return _code ??= SetupCode.Generate();
        }
    }
}
