using System;

namespace Vedetta.Agent.Core.Transport;

/// <summary>Esito di una chiamata all'API, già tradotto nel comportamento da tenere (docs/04-api.md, errori comuni).</summary>
public enum ApiOutcome
{
    Ok,

    /// <summary>401 con codice reenroll: cancellare l'identità e registrarsi di nuovo.</summary>
    Reenroll,

    /// <summary>401 senza codice: chiave non valida, riprovare ogni ora.</summary>
    Unauthorized,

    /// <summary>403: token di registrazione errato, scaduto o revocato.</summary>
    Forbidden,

    /// <summary>409 notApproved.</summary>
    NotApproved,

    /// <summary>409 disabled.</summary>
    Disabled,

    /// <summary>413: richiesta troppo grande.</summary>
    TooLarge,

    /// <summary>429: attendere RetryAfter.</summary>
    TooManyRequests,

    /// <summary>Altri 4xx: dati rifiutati, inutile riprovare.</summary>
    Rejected,

    /// <summary>Rete, timeout o 5xx: riprovare più tardi (coda offline).</summary>
    Transient,
}

public sealed class ApiResult<T> where T : class
{
    public ApiResult(ApiOutcome outcome, T? value = null, string? message = null, TimeSpan? retryAfter = null, int? statusCode = null)
    {
        Outcome = outcome;
        Value = value;
        Message = message;
        RetryAfter = retryAfter;
        StatusCode = statusCode;
    }

    public ApiOutcome Outcome { get; }

    public T? Value { get; }

    public string? Message { get; }

    public TimeSpan? RetryAfter { get; }

    public int? StatusCode { get; }

    public bool IsOk => Outcome == ApiOutcome.Ok;

    /// <summary>Descrizione breve per il log.</summary>
    public string Describe() =>
        (StatusCode.HasValue ? "HTTP " + StatusCode.Value + " " : string.Empty) + Outcome + (Message != null ? ": " + Message : string.Empty);
}

/// <summary>Risposta senza corpo (es. 202 di /snapshots).</summary>
public sealed class NoContent
{
}
