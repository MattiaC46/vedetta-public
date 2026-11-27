using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Vedetta.Server.Identity;

namespace Vedetta.Server.Tests;

/// <summary>
/// Server di test senza PostgreSQL: niente migrazioni, stringa di connessione fittizia (il DbContext
/// si può creare ma non si collega) e servizio di setup finto.
/// </summary>
public sealed class VedettaWebFactory : WebApplicationFactory<Program>
{
    public FakeSetupService Setup { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Vedetta:MigrateOnStartup", "false");
        builder.UseSetting("ConnectionStrings:Vedetta", "Host=localhost;Database=vedetta_test");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ISetupService>();
            services.AddSingleton<ISetupService>(Setup);
        });
    }

    /// <summary>Client HTTPS (i cookie sono Secure) che non segue i redirect.</summary>
    public HttpClient CreateHttpsClient() =>
        CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost"),
        });
}

public sealed class FakeSetupService : ISetupService
{
    public bool SetupRequired { get; set; }

    public Task<bool> IsSetupRequiredAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(SetupRequired);

    public Task LogSetupCodeIfNeededAsync(CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<SetupResult> CreateFirstAdminAsync(string setupCode, string userName, string password, CancellationToken cancellationToken = default) =>
        Task.FromResult(SetupResult.Fail("Non disponibile nei test."));
}
