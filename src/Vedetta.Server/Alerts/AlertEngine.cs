using Microsoft.EntityFrameworkCore;
using Vedetta.Server.Data;
using Vedetta.Server.Services;

namespace Vedetta.Server.Alerts;

/// <summary>
/// Controllo periodico degli avvisi (docs/03-server.md): ogni 60 s valuta agent.offline e agent.offline.long
/// e chiude gli avvisi degli agent non attivi. Gli avvisi dei volumi si valutano all'arrivo dei dati.
/// </summary>
public sealed class AlertEngine(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<AlertEngine> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Nei test (senza database) i lavori in background sono spenti.
        var enabled = configuration.GetValue("Vedetta:BackgroundJobs", configuration.GetValue("Vedetta:MigrateOnStartup", true));
        if (!enabled)
        {
            return;
        }

        try
        {
            // Lascia finire l'avvio (migrazioni) e dà tempo agli agent di farsi vivi dopo un riavvio del server.
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            using var timer = new PeriodicTimer(Interval);
            do
            {
                try
                {
                    await RunOnceAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Controllo periodico degli avvisi non riuscito");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VedettaDbContext>();
        var settings = scope.ServiceProvider.GetRequiredService<MonitoringSettings>();
        var alerts = scope.ServiceProvider.GetRequiredService<AlertService>();
        var time = scope.ServiceProvider.GetRequiredService<TimeDisplay>();

        var thresholds = await settings.GetThresholdsAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var agents = await db.Agents.ToListAsync(cancellationToken);
        var withOpenAlerts = await db.Alerts
            .Where(a => a.ResolvedAt == null && a.AgentId != null)
            .Select(a => a.AgentId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var agent in agents)
        {
            if (agent.Status != AgentStatus.Active)
            {
                if (withOpenAlerts.Contains(agent.Id))
                {
                    await alerts.ResolveAllAsync(agent.Id, now, cancellationToken);
                }

                continue;
            }

            var conditions = AlertEvaluator.EvaluateOffline(agent.LastSeenAt, agent.EnrolledAt, now, thresholds, time.FormatMinutes);
            await alerts.ApplyAsync(agent, AlertRules.OfflineScope, conditions, now, cancellationToken);
        }
    }
}
