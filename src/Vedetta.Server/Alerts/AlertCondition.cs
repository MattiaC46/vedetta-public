namespace Vedetta.Server.Alerts;

/// <summary>Condizione di avviso attiva, calcolata dai dati: l'AlertService apre, aggiorna o chiude gli avvisi di conseguenza.</summary>
public sealed record AlertCondition(string RuleKey, string Severity, string SubjectKey, string Title, object? Details = null);
