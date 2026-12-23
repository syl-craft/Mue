namespace Mue;

public interface IUpdateLog
{
    void Warn(Exception ex, string context);
}

public sealed class SilentUpdateLog : IUpdateLog
{
    public void Warn(Exception ex, string context) { }
}

public interface IUpdateSchedule
{
    bool Automatic { get; set; }
    DateTimeOffset LastCheck { get; }
    void RecordCheck(DateTimeOffset at);
}

public sealed class MemoryUpdateSchedule : IUpdateSchedule
{
    public bool Automatic { get; set; } = true;
    public DateTimeOffset LastCheck { get; private set; }
    public void RecordCheck(DateTimeOffset at) => LastCheck = at;
}

/// <summary>
/// Moment de la recherche automatique, quand elle est permise et activée.
/// </summary>
public enum AutomaticCheck
{
    /// <summary>20 s après le lancement, puis toutes les 15 min, au plus une fois toutes les 6 h.</summary>
    Periodic,
    /// <summary>Une seule fois, 20 s après le lancement, même si la dernière recherche date de moins de 6 h.</summary>
    AtStartup,
}

public sealed record UpdateServiceOptions
{
    public IUpdateNotesSource? NotesSource { get; init; }
    public IUpdatePendingStore PendingStore { get; init; } = new MemoryUpdatePendingStore();
    public IUpdateLog Log { get; init; } = new SilentUpdateLog();
    public IUpdateSchedule Schedule { get; init; } = new MemoryUpdateSchedule();
    public Func<bool> CanSearch { get; init; } = () => true;
    public AutomaticCheck AutomaticCheck { get; init; } = AutomaticCheck.Periodic;
    public TimeProvider Time { get; init; } = TimeProvider.System;
}
