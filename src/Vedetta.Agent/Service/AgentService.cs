using System;
using System.ServiceProcess;
using System.Threading;
using System.Threading.Tasks;

namespace Vedetta.Agent.Service;

/// <summary>Servizio Windows VedettaAgent (LocalSystem, avvio automatico ritardato: lo crea Install-VedettaAgent.ps1).</summary>
internal sealed class AgentService : ServiceBase
{
    public const string Name = "VedettaAgent";

    private CancellationTokenSource? _cancellation;
    private Task? _run;

    public AgentService()
    {
        ServiceName = Name;
        CanStop = true;
        CanShutdown = true;
        AutoLog = true;
    }

    protected override void OnStart(string[] args)
    {
        _cancellation = new CancellationTokenSource();
        var host = new AgentHost(echoToConsole: false);
        var token = _cancellation.Token;
        _run = Task.Run(() => host.RunAsync(token));
        // Se l'agent si ferma per un errore il servizio non deve restare "in esecuzione" senza fare nulla:
        // si arresta con codice di errore e Windows applica le azioni di ripristino (sc failureflag).
        _run.ContinueWith(OnRunFaulted, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    private void OnRunFaulted(Task run)
    {
        var error = run.Exception?.GetBaseException();
        try
        {
            // Il log su file potrebbe non esistere (es. cartella dati non sicura): si scrive anche nel registro eventi.
            EventLog.WriteEntry("Vedetta Agent si è fermato per un errore: " + error?.Message, System.Diagnostics.EventLogEntryType.Error);
        }
        catch (Exception)
        {
        }

        ExitCode = 1;
        Stop();
    }

    protected override void OnStop() => StopCore();

    protected override void OnShutdown() => StopCore();

    private void StopCore()
    {
        RequestAdditionalTime(30000);
        _cancellation?.Cancel();
        try
        {
            _run?.Wait(TimeSpan.FromSeconds(25));
        }
        catch (AggregateException)
        {
            // Annullamento o errore già scritto nel log dell'agent.
        }
    }
}
