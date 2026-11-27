namespace Vedetta.Contracts.Api;

/// <summary>Corpo delle risposte di errore dell'API agent.</summary>
public class ApiError
{
    /// <summary>Codice da <see cref="ApiErrorCodes"/>, oppure null.</summary>
    public string? Code { get; set; }

    public string? Message { get; set; }
}

/// <summary>Codici di errore che cambiano il comportamento dell'agent (docs/04-api.md).</summary>
public static class ApiErrorCodes
{
    /// <summary>401: l'identità è stata azzerata o eliminata, l'agent si registra di nuovo.</summary>
    public const string Reenroll = "reenroll";

    /// <summary>409: agent in attesa di approvazione, i dati non vengono accettati.</summary>
    public const string NotApproved = "notApproved";

    /// <summary>409: agent disattivato dall'amministratore, i dati non vengono accettati.</summary>
    public const string Disabled = "disabled";

    /// <summary>400: snapshot di tipo o versione non gestiti, o dati non validi.</summary>
    public const string InvalidSnapshot = "invalidSnapshot";
}
