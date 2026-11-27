using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Vedetta.Agent.Core.Collectors;
using Vedetta.Agent.Core.Config;
using Vedetta.Agent.Core.Json;
using Vedetta.Agent.Core.Settings;
using Vedetta.Agent.Core.State;
using Vedetta.Agent.Core.Transport;
using Vedetta.Contracts.Api;
using Vedetta.Contracts.Config;
using Vedetta.Contracts.Snapshots;

namespace Vedetta.Agent.Core.Runtime;

/// <summary>
/// Ciclo di vita dell'agent (docs/01-architettura.md, flusso dell'agent): registrazione, heartbeat ogni 60 s,
/// configurazione remota, collettori ai loro intervalli, coda offline.
/// </summary>
public sealed class AgentRunner
{
    public const string SnapshotKind = "snapshot";

    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan SettingsCheckInterval = TimeSpan.FromMinutes(5);
    private const int QueueItemsPerTick = 20;

    private readonly AgentDependencies _d;
    private readonly CollectorSchedule _schedule = new CollectorSchedule();
    private AgentState _state = new AgentState();
    private int _connectFailures;

    public AgentRunner(AgentDependencies dependencies)
    {
        _d = dependencies;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        _d.Log.Info("Vedetta Agent " + AgentInfo.Version + " avviato");
        _state = _d.StateStore.Load();

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await RunSessionAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _d.Log.Error("Errore imprevisto nel ciclo dell'agent: riparto tra un minuto", ex);
                await DelayAsync(TimeSpan.FromMinutes(1), cancellationToken).ConfigureAwait(false);
            }
        }

        _d.Log.Info("Vedetta Agent fermato");
    }

    /// <summary>Una sessione dura finché non cambiano server o identità; poi si riparte da capo.</summary>
    private async Task RunSessionAsync(CancellationToken cancellationToken)
    {
        var settings = _d.ReadSettings();
        _d.Log.Debug("Configurazione locale: ServerUrl=" + settings.ServerUrl + ", Group=" + settings.Group
            + ", pinning=" + (settings.CertThumbprint != null ? "sì" : "no"));
        var errors = settings.Validate();
        if (errors.Count > 0)
        {
            _d.Log.Error("Configurazione nel registro non valida (HKLM\\SOFTWARE\\Policies\\Vedetta\\Agent o HKLM\\SOFTWARE\\Vedetta\\Agent): "
                + string.Join("; ", errors) + ". Nuovo controllo tra 5 minuti.");
            await DelayAsync(TimeSpan.FromMinutes(5), cancellationToken).ConfigureAwait(false);
            return;
        }

        if (_state.HasIdentity && !string.Equals(_state.EnrolledServerUrl, settings.ServerUrl, StringComparison.OrdinalIgnoreCase))
        {
            _d.Log.Warn("ServerUrl cambiato da " + _state.EnrolledServerUrl + " a " + settings.ServerUrl + ": nuova registrazione");
            _state.ClearIdentity();
            SaveState();
        }

        AgentApiClient client;
        try
        {
            client = _d.CreateClient(settings);
            _connectFailures = 0;
        }
        catch (Exception ex)
        {
            _connectFailures++;
            var wait = RetryPolicy.GetDelay(_connectFailures);
            _d.Log.Error("Impossibile preparare la connessione a " + settings.ServerUrl + ": " + ex.Message
                + ". Nuovo tentativo tra " + Describe(wait) + ".");
            await DelayAsync(wait, cancellationToken).ConfigureAwait(false);
            return;
        }

        using (client)
        {
            if (!_state.HasIdentity && !await EnrollAsync(client, settings, cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            string apiKey;
            try
            {
                apiKey = _d.Protector.Unprotect(_state.ProtectedApiKey!);
            }
            catch (Exception ex)
            {
                _d.Log.Error("Impossibile decifrare la chiave API salvata: nuova registrazione", ex);
                _state.ClearIdentity();
                SaveState();
                return;
            }

            client.SetCredentials(_state.AgentId!, apiKey);
            await MainLoopAsync(client, settings, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<bool> EnrollAsync(AgentApiClient client, LocalSettings settings, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(settings.EnrollmentToken))
        {
            _d.Log.Error("L'agent non è registrato e manca EnrollmentToken nel registro: nuovo controllo tra 15 minuti");
            await DelayAsync(TimeSpan.FromMinutes(15), cancellationToken).ConfigureAwait(false);
            return false;
        }

        var host = _d.Host;
        var request = new EnrollRequest
        {
            EnrollmentToken = settings.EnrollmentToken!,
            Hostname = host.Hostname,
            Domain = host.Domain,
            MachineGuid = host.MachineGuid,
            ComputerSid = host.ComputerSid,
            OsCaption = host.OsCaption,
            OsBuild = host.OsBuild,
            AgentVersion = AgentInfo.Version,
            Group = settings.Group,
        };

        var result = await client.EnrollAsync(request, cancellationToken).ConfigureAwait(false);
        switch (result.Outcome)
        {
            case ApiOutcome.Ok:
                var response = result.Value!;
                _state.AgentId = response.AgentId;
                _state.ProtectedApiKey = _d.Protector.Protect(response.ApiKey);
                _state.EnrolledServerUrl = settings.ServerUrl;
                _state.Approved = response.Approved;
                _state.Config = null;
                SaveState();
                _connectFailures = 0;
                _d.Log.Info("Registrazione completata su " + settings.ServerUrl + " (agentId " + response.AgentId + ")"
                    + (response.Approved ? string.Empty : ": in attesa di approvazione nella dashboard"));
                return true;

            case ApiOutcome.Forbidden:
                _d.Log.Error("Registrazione rifiutata: token di registrazione errato, scaduto o revocato. Nuovo tentativo tra un'ora.");
                await DelayAsync(TimeSpan.FromHours(1), cancellationToken).ConfigureAwait(false);
                return false;

            case ApiOutcome.TooManyRequests:
                await DelayAsync(result.RetryAfter ?? TimeSpan.FromMinutes(1), cancellationToken).ConfigureAwait(false);
                return false;

            case ApiOutcome.Transient:
                _connectFailures++;
                var wait = RetryPolicy.GetDelay(_connectFailures);
                _d.Log.Warn("Server non raggiungibile per la registrazione (" + result.Describe() + "): nuovo tentativo tra " + Describe(wait));
                await DelayAsync(wait, cancellationToken).ConfigureAwait(false);
                return false;

            default:
                _d.Log.Error("Registrazione non riuscita (" + result.Describe() + "): nuovo tentativo tra 15 minuti");
                await DelayAsync(TimeSpan.FromMinutes(15), cancellationToken).ConfigureAwait(false);
                return false;
        }
    }

    private async Task MainLoopAsync(AgentApiClient client, LocalSettings settings, CancellationToken cancellationToken)
    {
        var now = _d.UtcNow();
        var nextHeartbeat = now;
        var nextSettingsCheck = now + SettingsCheckInterval;
        var heartbeatFailures = 0;
        var online = false;
        _schedule.Reset();

        while (!cancellationToken.IsCancellationRequested)
        {
            now = _d.UtcNow();

            if (now >= nextSettingsCheck)
            {
                nextSettingsCheck = now + SettingsCheckInterval;
                var current = _d.ReadSettings();
                if (current.ConnectionDiffers(settings))
                {
                    _d.Log.Info("Configurazione di connessione cambiata nel registro: riavvio della sessione");
                    return;
                }
            }

            if (now >= nextHeartbeat)
            {
                var heartbeat = await client.HeartbeatAsync(new HeartbeatRequest
                {
                    AgentVersion = AgentInfo.Version,
                    UptimeSeconds = _d.Host.GetUptimeSeconds(),
                    QueueLength = _d.Queue.Count,
                    ConfigVersion = _state.Config?.ConfigVersion ?? 0,
                }, cancellationToken).ConfigureAwait(false);

                switch (heartbeat.Outcome)
                {
                    case ApiOutcome.Ok:
                        if (!online && heartbeatFailures > 0)
                        {
                            _d.Log.Info("Server di nuovo raggiungibile");
                        }

                        online = true;
                        heartbeatFailures = 0;
                        nextHeartbeat = now + HeartbeatInterval;
                        await ApplyHeartbeatAsync(client, heartbeat.Value!, cancellationToken).ConfigureAwait(false);
                        break;

                    case ApiOutcome.Reenroll:
                        _d.Log.Warn("Il server chiede una nuova registrazione (identità azzerata o agent eliminato)");
                        _state.ClearIdentity();
                        SaveState();
                        return;

                    case ApiOutcome.Unauthorized:
                        online = false;
                        nextHeartbeat = now + TimeSpan.FromHours(1);
                        _d.Log.Error("Chiave API rifiutata dal server: nuovo tentativo tra un'ora");
                        break;

                    case ApiOutcome.TooManyRequests:
                        nextHeartbeat = now + (heartbeat.RetryAfter ?? HeartbeatInterval);
                        break;

                    default:
                        online = false;
                        heartbeatFailures++;
                        var wait = RetryPolicy.GetDelay(heartbeatFailures);
                        nextHeartbeat = now + wait;
                        if (heartbeatFailures == 1 || heartbeatFailures % 10 == 0)
                        {
                            _d.Log.Warn("Heartbeat non riuscito (" + heartbeat.Describe() + "), tentativo " + heartbeatFailures
                                + ": i dati restano nella coda offline");
                        }

                        break;
                }
            }

            if (_state.Approved && _state.HasIdentity)
            {
                var stop = await RunDueCollectorsAsync(client, online, cancellationToken).ConfigureAwait(false);
                if (stop)
                {
                    return;
                }

                if (online && _d.Queue.Count > 0)
                {
                    stop = await FlushQueueAsync(client, cancellationToken).ConfigureAwait(false);
                    if (stop)
                    {
                        return;
                    }
                }
            }

            await DelayAsync(_d.Tick, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ApplyHeartbeatAsync(AgentApiClient client, HeartbeatResponse response, CancellationToken cancellationToken)
    {
        if (response.Approved != _state.Approved)
        {
            _state.Approved = response.Approved;
            SaveState();
            if (response.Approved)
            {
                _d.Log.Info("Agent approvato o riattivato: avvio dei collettori");
                _schedule.Reset();
            }
            else
            {
                _d.Log.Warn("Agent in attesa di approvazione o disattivato nella dashboard: invio solo heartbeat");
            }
        }

        if (_state.Config != null && _state.Config.ConfigVersion == response.ConfigVersion)
        {
            return;
        }

        var result = await client.GetConfigAsync(cancellationToken).ConfigureAwait(false);
        if (!result.IsOk)
        {
            _d.Log.Warn("Configurazione remota non scaricata (" + result.Describe() + "): uso quella precedente");
            return;
        }

        var config = ConfigSanitizer.Sanitize(result.Value);
        _state.Config = config;
        SaveState();
        var now = _d.UtcNow();
        foreach (var collector in _d.Collectors)
        {
            var collectorSettings = ConfigSanitizer.For(config, collector.Type);
            if (collectorSettings != null)
            {
                _schedule.Shorten(collector.Type, now, collectorSettings.IntervalSeconds);
            }
        }

        _d.Log.Info("Configurazione remota aggiornata (versione " + config.ConfigVersion + ")");
    }

    /// <returns>true se la sessione va interrotta (nuova registrazione).</returns>
    private async Task<bool> RunDueCollectorsAsync(AgentApiClient client, bool online, CancellationToken cancellationToken)
    {
        var config = _state.Config ?? ConfigSanitizer.Sanitize(null);
        foreach (var collector in _d.Collectors)
        {
            var collectorSettings = ConfigSanitizer.For(config, collector.Type);
            if (collectorSettings == null || !collectorSettings.Enabled)
            {
                continue;
            }

            var now = _d.UtcNow();
            if (!_schedule.IsDue(collector.Type, now))
            {
                continue;
            }

            _schedule.MarkRun(collector.Type, now, collectorSettings.IntervalSeconds);
            if (!SafeIsApplicable(collector))
            {
                continue;
            }

            var envelope = await CollectAsync(collector, TimeSpan.FromSeconds(collectorSettings.TimeoutSeconds), cancellationToken).ConfigureAwait(false);
            var json = AgentJson.SerializeToUtf8(envelope);
            if (!online)
            {
                _d.Queue.Enqueue(SnapshotKind, collector.Type, json);
                continue;
            }

            var result = await client.SendSnapshotAsync(json, cancellationToken).ConfigureAwait(false);
            if (await HandleSendResultAsync(result, collector.Type, json, cancellationToken).ConfigureAwait(false))
            {
                return true;
            }
        }

        return false;
    }

    private async Task<bool> FlushQueueAsync(AgentApiClient client, CancellationToken cancellationToken)
    {
        foreach (var item in _d.Queue.Peek(QueueItemsPerTick))
        {
            byte[] json;
            try
            {
                json = _d.Queue.Read(item);
            }
            catch (Exception ex)
            {
                _d.Log.Warn("Elemento della coda illeggibile, scartato: " + item.FileName + " (" + ex.Message + ")");
                _d.Queue.Remove(item);
                continue;
            }

            var result = await client.SendSnapshotAsync(json, cancellationToken).ConfigureAwait(false);
            switch (result.Outcome)
            {
                case ApiOutcome.Ok:
                    _d.Queue.Remove(item);
                    break;
                case ApiOutcome.Reenroll:
                    _state.ClearIdentity();
                    SaveState();
                    return true;
                case ApiOutcome.Rejected:
                case ApiOutcome.TooLarge:
                    _d.Log.Warn("Elemento della coda rifiutato dal server, scartato: " + item.FileName + " (" + result.Describe() + ")");
                    _d.Queue.Remove(item);
                    break;
                default:
                    // Server di nuovo non disponibile, non approvato o limite di frequenza: si riprova più avanti.
                    if (result.Outcome == ApiOutcome.NotApproved || result.Outcome == ApiOutcome.Disabled)
                    {
                        _state.Approved = false;
                        SaveState();
                    }

                    return false;
            }
        }

        return false;
    }

    /// <returns>true se la sessione va interrotta.</returns>
    private Task<bool> HandleSendResultAsync(ApiResult<NoContent> result, string type, byte[] json, CancellationToken cancellationToken)
    {
        switch (result.Outcome)
        {
            case ApiOutcome.Ok:
                _d.Log.Debug("Snapshot " + type + " inviato");
                return Task.FromResult(false);

            case ApiOutcome.Reenroll:
                _d.Log.Warn("Il server chiede una nuova registrazione");
                _d.Queue.Enqueue(SnapshotKind, type, json);
                _state.ClearIdentity();
                SaveState();
                return Task.FromResult(true);

            case ApiOutcome.NotApproved:
            case ApiOutcome.Disabled:
                _d.Log.Warn("Snapshot " + type + " non accettato: agent in attesa di approvazione o disattivato");
                _state.Approved = false;
                SaveState();
                return Task.FromResult(false);

            case ApiOutcome.Rejected:
            case ApiOutcome.TooLarge:
                _d.Log.Error("Snapshot " + type + " rifiutato dal server (" + result.Describe() + "): scartato");
                return Task.FromResult(false);

            default:
                _d.Log.Warn("Snapshot " + type + " non inviato (" + result.Describe() + "): messo in coda");
                _d.Queue.Enqueue(SnapshotKind, type, json);
                return Task.FromResult(false);
        }
    }

    private async Task<SnapshotEnvelope> CollectAsync(ICollector collector, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var started = _d.UtcNow();
        var stopwatch = Stopwatch.StartNew();
        var context = new CollectorContext();
        object? data = null;

        var task = Task.Run(() => collector.Collect(context, cancellationToken), cancellationToken);
        var finished = await Task.WhenAny(task, Task.Delay(timeout, cancellationToken)).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (finished == task)
        {
            try
            {
                data = await task.ConfigureAwait(false);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                context.AddError("Raccolta non riuscita: " + ex.Message);
                _d.Log.Error("Collettore " + collector.Type + " non riuscito", ex);
            }
        }
        else
        {
            context.AddError("Raccolta interrotta dopo " + (int)timeout.TotalSeconds + " s");
            _d.Log.Warn("Collettore " + collector.Type + " interrotto dopo " + (int)timeout.TotalSeconds + " s");
            // L'eccezione del collettore interrotto va comunque osservata.
            _ = task.ContinueWith(t => { var ignored = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        }

        var errors = context.GetErrors();
        foreach (var error in errors.Take(10))
        {
            _d.Log.Warn("Collettore " + collector.Type + ": " + error);
        }

        return new SnapshotEnvelope
        {
            Type = collector.Type,
            SchemaVersion = collector.SchemaVersion,
            CollectedAtUtc = started,
            DurationMs = stopwatch.ElapsedMilliseconds,
            Errors = errors,
            Data = data,
        };
    }

    private bool SafeIsApplicable(ICollector collector)
    {
        try
        {
            return collector.IsApplicable();
        }
        catch (Exception ex)
        {
            _d.Log.Warn("Collettore " + collector.Type + ": controllo di applicabilità non riuscito (" + ex.Message + ")");
            return false;
        }
    }

    private void SaveState()
    {
        try
        {
            _d.StateStore.Save(_state);
        }
        catch (Exception ex)
        {
            _d.Log.Error("Impossibile salvare state.json", ex);
        }
    }

    private static Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) =>
        Task.Delay(delay, cancellationToken);

    private static string Describe(TimeSpan wait) =>
        wait.TotalMinutes >= 1 ? (int)wait.TotalMinutes + " min" : (int)wait.TotalSeconds + " s";
}
