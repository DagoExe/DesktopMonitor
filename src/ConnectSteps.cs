using System;
using System.Linq;

namespace DesktopMonitor;

/// <summary>Passi di una connessione, nell'ordine in cui vengono eseguiti.</summary>
public enum ConnectStep { Check, Network, Vpn, Reach, Prepare, Launch }

public enum StepState { Pending, Running, Done, Skipped, Warning, Failed, Cancelled }

/// <summary>Stato di un passo in un dato momento (immutabile: la UI riceve copie, mai l'oggetto che il lavoro modifica).</summary>
public sealed record StepInfo(
    ConnectStep Step, StepState State, string Detail, DateTime? Started, DateTime? Finished, string[] Log)
{
    public string Title => ConnectProgress.TitleOf(Step);

    /// <summary>Durata del passo (per quello in corso, fino a ora).</summary>
    public TimeSpan? Elapsed => Started is { } s ? (Finished ?? DateTime.Now) - s : null;

    public bool IsFinished => State is StepState.Done or StepState.Skipped or StepState.Warning
        or StepState.Failed or StepState.Cancelled;
}

/// <summary>
/// Avanzamento di una connessione, passo per passo. Viene aggiornato dal thread che si connette e avvisa con
/// <see cref="Changed"/> passando una copia di tutti i passi: chi lo mostra deve riportarla sul thread della UI.
/// </summary>
public sealed class ConnectProgress
{
    private readonly object _lock = new();
    private readonly StepInfo[] _steps = Enum.GetValues<ConnectStep>()
        .Select(s => new StepInfo(s, StepState.Pending, "", null, null, Array.Empty<string>())).ToArray();

    public event Action<StepInfo[]>? Changed;

    public static string TitleOf(ConnectStep s) => s switch
    {
        ConnectStep.Check => "Verifica",
        ConnectStep.Network => "Rete",
        ConnectStep.Vpn => "VPN",
        ConnectStep.Reach => "Computer",
        ConnectStep.Prepare => "File .rdp",
        ConnectStep.Launch => "Desktop remoto",
        _ => s.ToString(),
    };

    /// <summary>Copia dei passi così come sono ora.</summary>
    public StepInfo[] Snapshot() { lock (_lock) return (StepInfo[])_steps.Clone(); }

    /// <summary>Passo in esecuzione, se c'è.</summary>
    public ConnectStep? Current
    {
        get { lock (_lock) return _steps.FirstOrDefault(s => s.State == StepState.Running)?.Step; }
    }

    public int Warnings { get { lock (_lock) return _steps.Count(s => s.State == StepState.Warning); } }

    private void Set(ConnectStep step, Func<StepInfo, StepInfo> change)
    {
        StepInfo[] snap;
        lock (_lock)
        {
            _steps[(int)step] = change(_steps[(int)step]);
            snap = (StepInfo[])_steps.Clone();
        }
        Changed?.Invoke(snap);
    }

    private static string[] Append(string[] log, string text)
    {
        if (string.IsNullOrWhiteSpace(text) || (log.Length > 0 && log[^1].EndsWith(text, StringComparison.Ordinal))) return log;
        var line = $"{DateTime.Now:HH:mm:ss}  {text}";
        return log.Length < 40 ? log.Append(line).ToArray() : log.Skip(1).Append(line).ToArray();
    }

    /// <summary>Avvia un passo (se è già in corso ne aggiorna solo il testo).</summary>
    public void Begin(ConnectStep step, string detail) => Set(step, s => s with
    {
        State = StepState.Running,
        Detail = detail,
        Started = s.State == StepState.Running ? s.Started : DateTime.Now,
        Finished = null,
        Log = Append(s.Log, detail),
    });

    /// <summary>Nuovo messaggio per il passo in corso (es. lo stato letto dal client VPN).</summary>
    public void Detail(string text)
    {
        if (Current is { } step) Set(step, s => s with { Detail = text, Log = Append(s.Log, text) });
    }

    private void Finish(StepState state, string? detail)
    {
        if (Current is not { } step) return;
        Set(step, s => s with
        {
            State = state,
            Detail = detail ?? s.Detail,
            Finished = DateTime.Now,
            Log = detail != null ? Append(s.Log, detail) : s.Log,
        });
    }

    public void Done(string? detail = null) => Finish(StepState.Done, detail);

    /// <summary>Il passo è finito ma con qualcosa da segnalare: la connessione prosegue.</summary>
    public void Warn(string detail) => Finish(StepState.Warning, detail);

    /// <summary>Passo non necessario per questa connessione.</summary>
    public void Skip(ConnectStep step, string detail) =>
        Set(step, s => s with { State = StepState.Skipped, Detail = detail, Log = Append(s.Log, detail) });

    /// <summary>Interrompe il passo in corso (errore o annullamento).</summary>
    public void Abort(bool cancelled, string detail) =>
        Finish(cancelled ? StepState.Cancelled : StepState.Failed, detail);
}

/// <summary>
/// Errore già spiegato per l'utente: il messaggio dice cosa non va, il suggerimento cosa fare.
/// Gli altri errori vengono tradotti da <see cref="ErrorInfo.Describe"/>.
/// </summary>
public sealed class ConnectException : Exception
{
    public string? Hint { get; }

    public ConnectException(string message, string? hint = null, Exception? inner = null) : base(message, inner)
    {
        Hint = hint;
    }
}
