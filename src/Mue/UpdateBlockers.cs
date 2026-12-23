
namespace Mue;

[Flags]
public enum UpdateBlockerReason { None = 0, Image = 1, OpenFile = 2, WorkingDirectory = 4 }
public enum UpdateBlockerState { Idle, Closing, Checking, Closed, Failed }

public sealed class UpdateBlocker : System.ComponentModel.INotifyPropertyChanged
{
    private bool _selected;
    private bool _isRelay;
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    private UpdateBlockerState _state;
    public UpdateBlockerCloseResult? CloseResult { get; internal set; }
    private string? _relaunchedBy;
    private bool _respawnLimitReached;
    public int RespawnAttempt { get; internal set; }
    public UpdateBlockerReason Reason { get; init; } = UpdateBlockerReason.Image;
    public UpdateBlockerState State
    {
        get => _state;
        set { _state = value; Changed(nameof(State)); Changed(nameof(StatusText)); }
    }
    public string? RelaunchedBy
    {
        get => _relaunchedBy;
        set { _relaunchedBy = value; Changed(nameof(RelaunchText)); }
    }
    public bool RespawnLimitReached
    {
        get => _respawnLimitReached;
        set { _respawnLimitReached = value; Changed(nameof(RelaunchText)); }
    }
    private void Changed(string name) => PropertyChanged?.Invoke(this, new(name));
    public string ReasonText => UpdateTexts.T(Reason.HasFlag(UpdateBlockerReason.WorkingDirectory) ? "Update_WorkingDirectoryReason" : "Update_FilesReason");
    public string RelaunchText => RespawnLimitReached ? UpdateTexts.F("Update_RespawnLimit", RelaunchedBy)
        : RelaunchedBy != null ? UpdateTexts.F("Update_RelaunchedBy", RelaunchedBy) : "";
    public string StatusText => State == UpdateBlockerState.Idle ? "" : UpdateTexts.T("Update_Blocker" + State)
        + (State is UpdateBlockerState.Closed or UpdateBlockerState.Failed && CloseResult is { } result
            ? " · " + UpdatePresentation.CloseResultText(result) : "");
    public int Pid { get; init; }
    public string Name { get; init; } = "";
    public long Started { get; init; }
    public string File { get; init; } = "";
    public bool Unavailable { get; init; }
    public bool IsRelay
    {
        get => _isRelay;
        init { _isRelay = value; _selected = value; }
    }
    public string? ParentName { get; init; }
    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Selected)));
        }
    }
    public string Label => $"{Name} · PID {Pid}";
    public string DisplayName => IsRelay ? ParentName ?? UpdateTexts.T("Update_UnknownProgram") : Name;
    public string Detail => Unavailable ? UpdateTexts.F("Update_ProcessUnavailable", Pid) : Started > 0
        ? UpdateTexts.F("Update_ProcessDetail", FormatStarted(DateTime.FromFileTimeUtc(Started).ToLocalTime(), DateTime.Now), Pid)
        : UpdateTexts.F("Update_ProcessPid", Pid);
    public static string FormatStarted(DateTime started, DateTime now)
    {
        if (started.Date == now.Date) return started.ToString("t", UpdateTexts.Formatting);
        if (started.Date == now.Date.AddDays(-1)) return UpdateTexts.F("Update_ProcessYesterday", started.ToString("t", UpdateTexts.Formatting));
        return started.ToString("d", UpdateTexts.Formatting);
    }
}

public static class UpdateBlockers
{
    /// <summary>
    /// Sans heure de démarrage, l'identité se réduit au PID : un PID réutilisé passerait pour le processus ignoré.
    /// </summary>
    public static bool HasUnacceptedBlockers(IReadOnlyList<UpdateBlocker> blockers, UpdateShutdownBehavior behavior,
        IReadOnlySet<(int Pid, long Started)> ignored) => blockers
        .Where(b => behavior == UpdateShutdownBehavior.Refuse || b.Reason.HasFlag(UpdateBlockerReason.WorkingDirectory) || b.RespawnLimitReached || b.Started <= 0 || !ignored.Contains((b.Pid, b.Started))).Any();

    /// <summary>
    /// État de la case « Tout sélectionner » : <c>null</c> quand une partie seulement est cochée.
    /// </summary>
    public static bool? SelectionState(IReadOnlyCollection<UpdateBlocker> blockers)
    {
        var selectedCount = blockers.Count(b => b.Selected);
        if (selectedCount == 0) return false;
        return selectedCount == blockers.Count ? true : null;
    }

    /// <summary>
    /// Coche tout, sauf si tout l'était déjà : alors tout se décoche.
    /// </summary>
    public static void ToggleAll(IReadOnlyCollection<UpdateBlocker> blockers)
    {
        var selectAll = SelectionState(blockers) != true;
        foreach (var blocker in blockers) blocker.Selected = selectAll;
    }

    public static bool MatchesIdentity(UpdateBlocker blocker, long started) => blocker.Started > 0 && blocker.Started == started;

}
