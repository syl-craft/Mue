using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;

namespace Mue;

public enum UpdateState { Unavailable, Idle, Checking, Available, Downloading, Ready, Preparing, Installing, Failed }
public enum UpdateShutdownBehavior { Refuse, AskToQuit, Kill }

public interface IUpdateBackend
{
    UpdateShutdownBehavior ShutdownBehavior => UpdateShutdownBehavior.Kill;
    bool IsInstalled { get; }
    string CurrentVersion { get; }
    string ContentDirectory { get; }
    UpdateBlockerQuery BlockerQuery => UpdateBlockerQuery.ForDirectory(ContentDirectory);
    Task<UpdateRelease?> CheckAsync(CancellationToken token);
    Task DownloadAsync(UpdateRelease release, Action<int> progress, CancellationToken token);
    void Apply(UpdateRelease release);

    /// <summary>
    /// Installation sans fenêtre (<paramref name="silent"/>) et relancement au choix, pour la ligne de commande.
    /// Par défaut, un backend qui ne connaît pas ces réglages installe comme <see cref="Apply(UpdateRelease)"/>.
    /// </summary>
    void Apply(UpdateRelease release, bool silent, bool restart) => Apply(release);
}

public sealed record UpdateRelease(string Version, string Notes, object Package, long? Size = null);

/// <summary>
/// Seul l'hôte résident démarre la recherche périodique.
/// </summary>
public sealed class UpdateService : INotifyPropertyChanged, IDisposable
{
    private readonly IUpdateBackend _backend;
    private readonly UpdateServiceOptions _options;
    private IReadOnlyList<UpdateVersionNotes> _notesHistory = [];
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _download;
    private CancellationTokenSource? _search;
    private bool _automaticSearch;
    private Task? _polling;
    private bool _checked;
    public event PropertyChangedEventHandler? PropertyChanged;
    public UpdateState State { get; private set; }
    public UpdateRelease? Release { get; private set; }
    public int Progress { get; private set; }
    public bool Busy => State is UpdateState.Checking or UpdateState.Downloading or UpdateState.Preparing or UpdateState.Installing;
    public bool CanCheck => _backend.IsInstalled && !Busy;
    public bool CanInstall => Release is not null && !Busy;
    public bool IsDownloading => State == UpdateState.Downloading;
    /// <summary>
    /// Attente sans pourcentage : la préparation et la fermeture n'ont pas d'avancement mesurable.
    /// </summary>
    public bool IsIndeterminate => State is UpdateState.Preparing or UpdateState.Installing;
    public bool ShowsProgress => IsDownloading || IsIndeterminate;
    public bool HasRelease => Release is not null;
    public bool IsUnavailable => State == UpdateState.Unavailable;
    public string Notes => Release?.Notes ?? "";
    public string CurrentVersion => _backend.CurrentVersion;
    public string VersionIndicator => HasRelease
        ? UpdateTexts.F("Update_VersionTransition", CurrentVersion.TrimStart('v'), Release?.Version)
        : UpdateTexts.F("Update_VersionOnly", CurrentVersion.TrimStart('v'));
    public UpdatePresentation Presentation => UpdatePresentation.For(State, _checked);
    public string Heading => UpdateTexts.F(Presentation.TitleKey, Release?.Version);
    public string StateLabel => UpdateTexts.T(Presentation.LabelKey).ToUpper(UpdateTexts.Formatting);
    public string SecondaryLabel => UpdateTexts.T(Presentation.SecondaryKey);
    public string PrimaryLabel => UpdateTexts.T(Presentation.PrimaryKey);
    public bool SecondaryEnabled => Presentation.Secondary != UpdateAction.None;
    public bool PrimaryEnabled => Presentation.PrimaryEnabled;
    public bool PrimaryAccent => Presentation.PrimaryAccent;
    public string NewVersion => Release?.Version ?? "";
    public UpdateNotes ParsedNotes { get; private set; } = UpdateNotes.Parse("");
    public string ReleaseMetadata => string.Join(" · ", new[] {
        ParsedNotes.Date is { } date ? UpdateTexts.F("Update_Published", date.ToString("d", UpdateTexts.Formatting)) : null,
        Release?.Size is > 0 ? UpdateTexts.F("Update_Size", Release.Size.Value / 1_000_000d) : null,
    }.Where(value => value != null));
    public string DownloadSize => Release?.Size is > 0 && IsDownloading
        ? UpdateTexts.F("Update_DownloadSize", Release.Size.Value * (Progress / 100d) / 1_000_000d, Release.Size.Value / 1_000_000d) : "";
    public string LastChecked => FormatLastChecked(_options.Schedule.LastCheck, _options.Time.GetUtcNow());
    public static string FormatLastChecked(DateTimeOffset lastCheck, DateTimeOffset now)
    {
        if (lastCheck == default) return UpdateTexts.T("Update_NeverChecked");
        var age = now - lastCheck;
        if (age.TotalMinutes < 1) return UpdateTexts.T("Update_CheckedNow");
        if (age.TotalHours < 1) return UpdateTexts.F("Update_CheckedMinutes", (int)age.TotalMinutes);
        if (age.TotalDays < 1) return UpdateTexts.F("Update_CheckedHours", (int)age.TotalHours);
        return UpdateTexts.F("Update_CheckedDays", (int)age.TotalDays);
    }
    public string ContentDirectory => _backend.ContentDirectory;
    public UpdateShutdownBehavior ShutdownBehavior => _backend.ShutdownBehavior;
    public UpdateBlockerQuery BlockerQuery => _backend.BlockerQuery;
    public bool Automatic
    {
        get => _options.Schedule.Automatic;
        set
        {
            _options.Schedule.Automatic = value;
            if (!value && _automaticSearch) _search?.Cancel();
            Notify();
        }
    }
    public string Status => State switch
    {
        UpdateState.Unavailable => UpdateTexts.T("Update_Unavailable"),
        UpdateState.Checking => UpdateTexts.T("Update_Checking"),
        UpdateState.Available => UpdateTexts.F("Update_Available", Release?.Version),
        UpdateState.Downloading => UpdateTexts.F("Update_Downloading", Progress),
        UpdateState.Ready => UpdateTexts.T("Update_ReadyHelp"),
        UpdateState.Preparing => UpdateTexts.T("Update_Preparing"),
        UpdateState.Installing => UpdateTexts.T("Update_Installing"),
        UpdateState.Failed => UpdateTexts.T("Update_Failed"),
        _ => UpdateTexts.T(_checked ? "Update_UpToDate" : "Update_NotChecked"),
    };
    public UpdateService(IUpdateBackend backend, UpdateServiceOptions? options = null)
    {
        _backend = backend;
        _options = options ?? new UpdateServiceOptions();
        State = backend.IsInstalled ? UpdateState.Idle : UpdateState.Unavailable;
        UpdateTexts.LanguageChanged += LanguageChanged;
    }
    private void LanguageChanged(object? sender, EventArgs e) => Notify();
    private void Notify() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    public Task CheckAsync() => CheckAsync(automatic: false);

    /// <summary>Recherche manuelle ; faux si elle n'a pas eu lieu (permission refusée, recherche en cours, version prête).</summary>
    internal Task<bool> TryCheckAsync() => CheckAsync(automatic: false);

    private async Task<bool> CheckAsync(bool automatic)
    {
        if (!_options.CanSearch() || !CanCheck || State == UpdateState.Ready) return false;
        using var search = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _search = search;
        _automaticSearch = automatic;
        var previousState = State;
        State = UpdateState.Checking; Notify();
        try
        {
            _options.Schedule.RecordCheck(_options.Time.GetUtcNow());
            var release = automatic ? await _backend.CheckAsync(search.Token)
                : await Task.Run(() => _backend.CheckAsync(search.Token));
            search.Token.ThrowIfCancellationRequested();
            Release = release;
            ParsedNotes = UpdateNotes.Parse(Release?.Notes ?? "");
            _notesHistory = (await GetHistoryAsync(Release?.Version ?? CurrentVersion, null, [], search.Token)).Versions;
            search.Token.ThrowIfCancellationRequested();
            _checked = true;
            State = Release is null ? UpdateState.Idle : UpdateState.Available;
        }
        catch (OperationCanceledException) when (search.IsCancellationRequested) { State = previousState; }
        catch (Exception ex) { _options.Log.Warn(ex, "Update check failed"); State = UpdateState.Failed; }
        finally { _search = null; _automaticSearch = false; }
        Notify();
        return true;
    }
    public async Task<bool> DownloadAsync()
    {
        if (State == UpdateState.Ready) return true;
        var release = Release;
        if (!CanInstall || release == null) return false;
        using var download = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _download = download; State = UpdateState.Downloading; Progress = 0; Notify();
        var progress = new Progress<int>(p =>
        {
            if (State != UpdateState.Downloading || _download != download) return;
            Progress = Math.Clamp(p, 0, 100); Notify();
        });
        try
        {
            await Task.Run(() => _backend.DownloadAsync(release, ((IProgress<int>)progress).Report, download.Token));
            download.Token.ThrowIfCancellationRequested();
            Progress = 100;
            State = UpdateState.Ready;
        }
        catch (OperationCanceledException) { State = UpdateState.Available; }
        catch (Exception ex) { _options.Log.Warn(ex, "Update download failed"); State = UpdateState.Failed; }
        finally { _download = null; Notify(); }
        return State == UpdateState.Ready;
    }
    public void CancelDownload() => _download?.Cancel();

    /// <summary>
    /// Entre le téléchargement et la fermeture : écritures en attente, recherche des processus bloquants.
    /// </summary>
    public void BeginPreparation()
    {
        if (State != UpdateState.Ready) throw new InvalidOperationException("Update is not downloaded");
        State = UpdateState.Preparing; Notify();
    }

    /// <summary>
    /// Mise à jour abandonnée ou reportée : la version téléchargée reste prête à installer.
    /// </summary>
    public void CancelPreparation()
    {
        if (State != UpdateState.Preparing) return;
        State = UpdateState.Ready; Notify();
    }

    public void Apply() => Apply(release => _backend.Apply(release));

    /// <summary>Installation pour la ligne de commande : sans fenêtre si <paramref name="silent"/>, relancement au choix.</summary>
    public void Apply(bool silent, bool restart) => Apply(release => _backend.Apply(release, silent, restart));

    private void Apply(Action<UpdateRelease> applyRelease)
    {
        if (State is not (UpdateState.Ready or UpdateState.Preparing) || Release is null)
            throw new InvalidOperationException("Update is not ready");
        try
        {
            SaveInstallation(new(CurrentVersion, Release.Version, _options.Time.GetUtcNow(), Release.Notes) { History = _notesHistory });
            _options.PendingStore.ExpectedVersion = Release.Version;
            applyRelease(Release);
            State = UpdateState.Installing;
        }
        catch
        {
            State = UpdateState.Ready;
            _options.PendingStore.ExpectedVersion = null;
            SaveInstallation(null);
            Notify();
            throw;
        }
        Notify();
    }
    private UpdateLaunchOutcome? _lastLaunch;
    /// <summary>Dernier constat de cette instance, y compris si l'hôte a déjà appelé VerifyLaunch.</summary>
    public UpdateLaunchOutcome? LastLaunch => _lastLaunch;
    private void SaveInstallation(UpdateInstallationReceipt? receipt)
    {
        if (_options.PendingStore is not IUpdateInstallationStore store) return;
        try { store.Installation = receipt; }
        catch (Exception ex) { _options.Log.Warn(ex, "Cannot store installation presentation"); }
    }
    /// <summary>Diagnostic asynchrone, même si VerifyLaunch a déjà consommé le marqueur. Aucun effet de préparation.</summary>
    public async Task<UpdateRollbackDiagnosis?> GetRollbackDiagnosisAsync(IUpdateDialogHost host, CancellationToken token = default)
    {
        var launch = _lastLaunch ?? VerifyLaunch();
        if (launch.Result != UpdateLaunchResult.RolledBack) return null;
        string? tail = null;
        if (_backend is IUpdateRollbackLog source)
        {
            try { tail = await Task.Run(() => source.ReadTailAsync(token), token).WaitAsync(TimeSpan.FromSeconds(1), token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception ex) { _options.Log.Warn(ex, "Cannot read installation diagnosis"); }
        }
        try
        {
            var scan = await Task.Run(() => host.Finder.Find(BlockerQuery, host.Classifier), token)
                .WaitAsync(TimeSpan.FromSeconds(3), token);
            return new(launch, UpdateRollbackLog.Analyze(tail), scan);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _options.Log.Warn(ex, "Cannot inspect installation blockers");
            return new(launch, UpdateRollbackLog.Analyze(tail), new([]), ScanFailed: true);
        }
    }

    public UpdateLaunchOutcome VerifyLaunch()
    {
        var expected = _options.PendingStore.ExpectedVersion;
        var current = CurrentVersion;
        if (expected == null) return new(UpdateLaunchResult.None, null, current);
        UpdateInstallationReceipt? receipt = null;
        try { receipt = (_options.PendingStore as IUpdateInstallationStore)?.Installation; }
        catch (Exception ex) { _options.Log.Warn(ex, "Cannot read installation presentation"); }
        _options.PendingStore.ExpectedVersion = null;
        SaveInstallation(null);
        var result = expected.TrimStart('v') == current.TrimStart('v')
            ? UpdateLaunchResult.Succeeded : UpdateLaunchResult.RolledBack;
        var matches = receipt?.TargetVersion?.TrimStart('v') == expected.TrimStart('v');
        var now = _options.Time.GetUtcNow();
        return _lastLaunch = new(result, expected, current)
        {
            PreviousVersion = matches ? receipt!.PreviousVersion : null,
            Duration = matches && receipt!.StartedAt > DateTimeOffset.MinValue && receipt.StartedAt <= now
                ? now - receipt.StartedAt : null,
            Notes = matches ? receipt!.Notes ?? "" : "",
            History = matches ? receipt!.History ?? [] : [],
        };
    }
    public Task<UpdateHistory> GetHistoryAsync(UpdateLaunchOutcome outcome, IUpdateNotesSource? source = null, CancellationToken token = default) =>
        GetHistoryAsync(outcome.CurrentVersion, outcome.PreviousVersion,
            outcome.History.Concat(string.IsNullOrWhiteSpace(outcome.Notes) ? [] : new[] { new UpdateVersionNotes(outcome.CurrentVersion, outcome.Notes) }), token, source);

    private async Task<UpdateHistory> GetHistoryAsync(string installed, string? previous, IEnumerable<UpdateVersionNotes> saved, CancellationToken token, IUpdateNotesSource? source = null)
    {
        var versions = saved.ToList();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromSeconds(15));
            var provider = source ?? _options.NotesSource ?? _backend as IUpdateNotesSource;
            if (provider != null) versions.InsertRange(0, await provider.GetNotesAsync(timeout.Token).WaitAsync(timeout.Token).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _options.Log.Warn(ex, "Cannot read release history"); }
        if (Release is { } release && !string.IsNullOrWhiteSpace(release.Notes)) versions.Insert(0, new(release.Version, release.Notes));
        return new(versions, installed, previous);
    }
    public void StartPolling() => _polling ??= PollAsync();
    private async Task PollAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), _options.Time, _lifetime.Token);
            if (_options.AutomaticCheck == AutomaticCheck.AtStartup)
            {
                if (_options.CanSearch() && Automatic && CanCheck) _ = CheckAsync(automatic: true);
                return;
            }
            while (!_lifetime.IsCancellationRequested)
            {
                var allowed = _options.CanSearch() && Automatic;
                if (!allowed && _automaticSearch) _search?.Cancel();
                if (allowed && CanCheck)
                {
                    var now = _options.Time.GetUtcNow();
                    if (now - _options.Schedule.LastCheck >= TimeSpan.FromHours(6))
                    {
                        _ = CheckAsync(automatic: true);
                    }
                }
                await Task.Delay(TimeSpan.FromMinutes(15), _options.Time, _lifetime.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _options.Log.Warn(ex, "Update scheduler stopped"); }
    }
    public void Dispose()
    {
        _lifetime.Cancel(); CancelDownload();
        UpdateTexts.LanguageChanged -= LanguageChanged;
    }
}
