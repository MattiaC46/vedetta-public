using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Vedetta.Server.Agents;
using Vedetta.Server.Alerts;
using Vedetta.Server.Components;
using Vedetta.Server.Components.Account;
using Vedetta.Server.Data;
using Vedetta.Server.Identity;
using Vedetta.Server.Security;
using Vedetta.Server.Services;

// Interfaccia in italiano: formati di data e numeri it-IT.
var italian = CultureInfo.GetCultureInfo("it-IT");
CultureInfo.DefaultThreadCurrentCulture = italian;
CultureInfo.DefaultThreadCurrentUICulture = italian;

var builder = WebApplication.CreateBuilder(args);

// La stringa di connessione si legge solo quando serve il DbContext:
// così i test di integrazione possono avviare il server senza database.
builder.Services.AddDbContext<VedettaDbContext>((services, options) =>
{
    var connectionString = services.GetRequiredService<IConfiguration>().GetConnectionString("Vedetta");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException(
            "Manca la stringa di connessione 'ConnectionStrings:Vedetta' (variabile d'ambiente ConnectionStrings__Vedetta).");
    }

    VedettaDbContext.Configure(options, connectionString);
});

// Regole di docs/03-server.md: password di almeno 12 caratteri, blocco dopo 5 tentativi per 15 minuti.
builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Password.RequiredLength = 12;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.User.RequireUniqueEmail = false;
    })
    .AddEntityFrameworkStores<VedettaDbContext>()
    .AddDefaultTokenProviders()
    .AddErrorDescriber<ItalianIdentityErrorDescriber>();

// Cookie di sessione (nessun "ricordami"): 8 ore, rinnovate con l'attività. Vedi docs/08-sicurezza.md.
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "Vedetta.Auth";
    ApplySecureCookie(options);
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
    options.LoginPath = "/account/login";
    options.LogoutPath = "/account/logout";
    options.AccessDeniedPath = "/account/access-denied";
});
foreach (var scheme in new[] { IdentityConstants.TwoFactorUserIdScheme, IdentityConstants.TwoFactorRememberMeScheme, IdentityConstants.ExternalScheme })
{
    builder.Services.Configure<CookieAuthenticationOptions>(scheme, ApplySecureCookie);
}

// Utenti bloccati, password reimpostate o 2FA azzerata: la sessione decade entro 5 minuti.
builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.FromMinutes(5));

builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = "Vedetta.Antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
});

// Chiavi di Data Protection (cookie, token, in futuro password SMTP) nel volume /data/keys.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("Vedetta");
var keysPath = builder.Configuration["Vedetta:DataProtectionKeysPath"];
if (!string.IsNullOrWhiteSpace(keysPath))
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

// Limite sui tentativi di accesso: 10 invii di form al minuto per indirizzo IP (login, 2FA, setup).
// Stesso limite sulla registrazione degli agent (docs/04-api.md).
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
        await context.HttpContext.Response.WriteAsync("Troppi tentativi: riprova tra un minuto.", cancellationToken);
    };
    options.AddPolicy(RateLimitPolicies.Login, context =>
        HttpMethods.IsPost(context.Request.Method)
            ? RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "sconosciuto",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                })
            : RateLimitPartition.GetNoLimiter("lettura"));
    options.AddPolicy(RateLimitPolicies.Enroll, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            "enroll:" + (context.Connection.RemoteIpAddress?.ToString() ?? "sconosciuto"),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            }));
    options.AddPolicy(RateLimitPolicies.Agent, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            "agent:" + (context.Connection.RemoteIpAddress?.ToString() ?? "sconosciuto"),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 600,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            }));
});

// Gli agent inviano il corpo JSON compresso gzip (docs/04-api.md).
builder.Services.AddRequestDecompression();

builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<ISetupService, SetupService>();
builder.Services.AddSingleton<TimeDisplay>();
builder.Services.AddScoped<AuditLogger>();
builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<UserAdminService>();
builder.Services.AddScoped<MonitoringSettings>();
builder.Services.AddScoped<AlertService>();
builder.Services.AddScoped<SnapshotIngestService>();
builder.Services.AddScoped<EndpointAdminService>();
builder.Services.AddScoped<EndpointQueries>();
builder.Services.AddSingleton<AgentPackage>();
builder.Services.AddHostedService<AlertEngine>();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

if (app.Configuration.GetValue("Vedetta:MigrateOnStartup", true))
{
    await DatabaseInitializer.InitializeAsync(app.Services, app.Logger);
    await app.Services.GetRequiredService<ISetupService>().LogSetupCodeIfNeededAsync();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error", createScopeForErrors: true);
}

// API agent: corpo limitato anche dopo la decompressione gzip (la decompressione usa lo stesso limite).
app.Use((context, next) =>
{
    if (context.Request.Path.StartsWithSegments(Vedetta.Contracts.ApiRoutes.AgentBase)
        && context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
    {
        limit.MaxRequestBodySize = AgentApiEndpoints.MaxBodyBytes;
    }

    return next(context);
});
app.UseRequestDecompression();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<TwoFactorEnforcementMiddleware>();
app.UseRateLimiter();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();
app.MapAccountEndpoints();
app.MapAgentApi();
app.MapAgentDownloads();

// Controllo di stato per Docker e Caddy: anonimo e senza dati sensibili.
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();

static void ApplySecureCookie(CookieAuthenticationOptions options)
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
}

// Rende Program visibile ai test di integrazione (WebApplicationFactory).
public partial class Program { }
