namespace Mue;

public enum UpdateInstallationPhase { Searching, Blockers, Closing, Installing, Succeeded, Failed }
public enum UpdateInstallationStatus { Waiting, Working, Done, Relaunched, Failed }

public sealed record UpdateInstallationStep(string Label, UpdateInstallationStatus Status)
{
    public string StatusText => UpdateTexts.T(Status switch
    {
        UpdateInstallationStatus.Waiting => "Install_Waiting",
        UpdateInstallationStatus.Working => "Install_InProgress",
        UpdateInstallationStatus.Done => "Install_StepDone",
        _ => "Install_StepFailed",
    });
}

/// <summary>Présentation commune aux deux fenêtres natives, sans horloge ni dépendance à une fenêtre.</summary>
public sealed record UpdateInstallationPresentation(UpdateInstallationPhase Phase, string CurrentVersion = "", string TargetVersion = "",
    int Closed = 0, int Selected = 0, int Total = 0, int Step = 1, bool StepFailed = false, TimeSpan? Duration = null, bool HasIgnoredBlockers = false)
{
    public bool Busy => Phase is UpdateInstallationPhase.Searching or UpdateInstallationPhase.Closing or UpdateInstallationPhase.Installing;
    public bool ShowList => Phase is UpdateInstallationPhase.Blockers or UpdateInstallationPhase.Closing;
    public bool ShowBar => Phase is UpdateInstallationPhase.Closing or UpdateInstallationPhase.Installing;
    // Le backend ne donne pas de pourcentage de copie. Les étapes sont les seuls jalons connus.
    public double Progress => Phase switch
    {
        UpdateInstallationPhase.Closing => .4 * Math.Clamp((double)Closed / Math.Max(Selected, 1), 0, 1),
        UpdateInstallationPhase.Installing => .4 + .2 * Math.Clamp(Step, 1, 3),
        UpdateInstallationPhase.Succeeded => 1,
        UpdateInstallationPhase.Failed => .8,
        _ => 0,
    };
    public string ColorKey => Phase == UpdateInstallationPhase.Succeeded ? "Brush.Success" : Phase == UpdateInstallationPhase.Failed ? "Brush.Danger" : "Brush.Accent";
    public string Eyebrow => UpdateTexts.T("Install_State_" + Phase).ToUpper(UpdateTexts.Formatting);
    public string Title => Phase switch
    {
        UpdateInstallationPhase.Searching => UpdateTexts.T("Install_SearchTitle"),
        UpdateInstallationPhase.Blockers => UpdateTexts.F("Install_BlockersTitle", Total),
        UpdateInstallationPhase.Closing => UpdateTexts.T("Install_ClosingTitle"),
        UpdateInstallationPhase.Installing => UpdateTexts.F(StepFailed ? "Install_InterruptedTitle" : "Install_InstallingTitle", Version(TargetVersion)),
        UpdateInstallationPhase.Succeeded => UpdateTexts.F("Install_SuccessTitle", Version(TargetVersion)),
        _ => UpdateTexts.F("Install_FailedTitle", Version(TargetVersion)),
    };
    public string Explanation => Phase switch
    {
        UpdateInstallationPhase.Searching => UpdateTexts.F("Install_SearchHelp", Version(TargetVersion)),
        UpdateInstallationPhase.Blockers => UpdateTexts.T("Install_BlockersHelp"),
        UpdateInstallationPhase.Closing => UpdateTexts.T("Install_ClosingHelp"),
        UpdateInstallationPhase.Installing => UpdateTexts.T("Install_InstallingHelp"),
        UpdateInstallationPhase.Succeeded => Duration is { } elapsed ? UpdateTexts.F("Install_SuccessDuration", Math.Max(0, (int)elapsed.TotalSeconds)) : UpdateTexts.T("Install_SuccessHelp"),
        _ => UpdateTexts.F("Install_FailedHelp", Version(CurrentVersion)),
    };
    public string CenterLabel => Phase == UpdateInstallationPhase.Succeeded ? Version(TargetVersion) : Phase == UpdateInstallationPhase.Failed ? Version(CurrentVersion)
        : string.IsNullOrEmpty(CurrentVersion + TargetVersion) ? "" : Version(CurrentVersion) + " → " + Version(TargetVersion);
    public string BarLabel => Phase == UpdateInstallationPhase.Closing ? $"{Closed} / {Selected}" : UpdateTexts.T("Install_InProgress");
    public double BarProgress => Phase == UpdateInstallationPhase.Closing ? Math.Clamp((double)Closed / Math.Max(Selected, 1), 0, 1) : Progress;
    public string BusyLabel => Phase switch
    {
        UpdateInstallationPhase.Closing => UpdateTexts.F("Install_ClosingCount", Closed, Selected),
        UpdateInstallationPhase.Installing => UpdateTexts.F("Install_InstallingTitle", Version(TargetVersion)),
        _ => UpdateTexts.T("Install_Searching"),
    };
    public IReadOnlyList<UpdateInstallationStep> Steps => new[]
    {
        UpdateTexts.T(HasIgnoredBlockers ? "Install_StepChecked" : "Install_StepClosed"), UpdateTexts.T("Install_StepExiting"),
        UpdateTexts.F("Install_StepInstalling", Version(TargetVersion)), UpdateTexts.T("Install_StepRestart"),
    }.Select((label, index) => new UpdateInstallationStep(label,
        StepFailed && index == Step ? UpdateInstallationStatus.Failed : Phase == UpdateInstallationPhase.Succeeded || index < Step
            ? UpdateInstallationStatus.Done : index == Step ? UpdateInstallationStatus.Working : UpdateInstallationStatus.Waiting)).ToArray();
    public static string Version(string version) => string.IsNullOrWhiteSpace(version) ? "—" : "v" + version.TrimStart('v', 'V');
    public static UpdateInstallationStatus Status(UpdateBlocker b) => b.State switch
    {
        UpdateBlockerState.Closed => UpdateInstallationStatus.Done,
        UpdateBlockerState.Closing or UpdateBlockerState.Checking => UpdateInstallationStatus.Working,
        UpdateBlockerState.Failed => UpdateInstallationStatus.Failed,
        _ => b.RelaunchedBy != null ? UpdateInstallationStatus.Relaunched : UpdateInstallationStatus.Waiting,
    };
    public static string GroupColor(UpdateBlockerGroup group) => group.IsRelay ? "Brush.GroupRelay"
        : group.Processes.Any(b => b.Reason.HasFlag(UpdateBlockerReason.WorkingDirectory)) ? "Brush.GroupDirectory" : "Brush.GroupFiles";
    public static IReadOnlyList<UpdateBlockerGroup> Groups(IReadOnlyList<UpdateBlocker> blockers) => blockers
        .GroupBy(b => b.IsRelay ? "relay" : b.Reason.HasFlag(UpdateBlockerReason.WorkingDirectory) ? "directory" : "program:" + b.Name, StringComparer.OrdinalIgnoreCase)
        .OrderBy(g => g.Key == "relay" ? 0 : g.Key == "directory" ? 1 : 2)
        .Select(g => new UpdateBlockerGroup(g.First().IsRelay, g.First().Name, g.ToArray())
        { Title = g.Key == "relay" ? UpdateTexts.T("Install_RelayGroup") : g.Key == "directory" ? UpdateTexts.T("Install_DirectoryGroup") : null }).ToArray();
    public static string GroupReason(UpdateBlockerGroup group) => UpdateTexts.T(group.Processes.Any(b => b.Reason.HasFlag(UpdateBlockerReason.WorkingDirectory))
        ? group.Processes.Any(b => (b.Reason & (UpdateBlockerReason.Image | UpdateBlockerReason.OpenFile)) != 0) ? "Install_ReasonBoth" : "Install_ReasonDirectory" : "Install_ReasonFiles");
    public static string RowMeta(UpdateBlocker b) => b.State == UpdateBlockerState.Closed ? UpdateTexts.T("Install_Closed")
        : b.State == UpdateBlockerState.Failed ? b.StatusText : b.RelaunchedBy != null ? b.RespawnLimitReached ? b.RelaunchText
            : UpdateTexts.F("Install_Relaunched", b.RelaunchedBy, Math.Clamp(b.RespawnAttempt, 1, 3)) : b.Detail;
    public static IReadOnlyList<string> Highlights(UpdateNotes notes) => notes.Blocks.Where(b => b.Kind == UpdateNoteKind.Bullet)
        .Select(b => string.Concat(b.Inlines.Select(i => i.Text))).Where(t => !string.IsNullOrWhiteSpace(t)).Take(5).ToArray();
}
