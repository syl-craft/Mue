namespace Mue;

/// <summary>Suit les groupes dont la fermeture a été autorisée, sans jamais agir sur le parent.</summary>
public sealed class UpdateBlockerResolution
{
    private sealed class Group
    {
        public HashSet<(int, long)> Closed { get; } = [];
        public HashSet<(int, long)> Seen { get; } = [];
        public bool Authorized = true;
        public Dictionary<(int, long), (bool Limited, int Attempt)> Relaunched { get; } = [];
        public int Retries;
    }
    private readonly Dictionary<string, Group> _groups = new(StringComparer.OrdinalIgnoreCase);
    private static string Key(UpdateBlocker b) => b.IsRelay ? "relay" : "program:" + b.Name;

    /// <summary>Conserve le résultat d'une fermeture quand un nouveau scan retrouve la même identité.</summary>
    public static void RestoreCloseResult(UpdateBlocker candidate, UpdateBlocker previous)
    {
        if (candidate.Pid == previous.Pid && candidate.Started == previous.Started)
            candidate.CloseResult = previous.CloseResult;
    }

    /// <summary>Mémorise les identités déjà présentes ; un choix partiel n'autorise pas les générations futures du groupe.</summary>
    public void AuthorizeGroups(IReadOnlyList<UpdateBlocker> all, IReadOnlyList<UpdateBlocker> selected)
    {
        Remember(all);
        var identities = selected.Select(b => (b.Pid, b.Started)).ToHashSet();
        foreach (var candidates in all.GroupBy(Key, StringComparer.OrdinalIgnoreCase))
            _groups[candidates.Key].Authorized = candidates.All(b => identities.Contains((b.Pid, b.Started)));
    }

    public void Remember(IReadOnlyList<UpdateBlocker> blockers)
    {
        foreach (var blocker in blockers)
        {
            if (!_groups.TryGetValue(Key(blocker), out var group)) _groups[Key(blocker)] = group = new();
            group.Seen.Add((blocker.Pid, blocker.Started));
        }
    }

    public async Task<UpdateBlockerCloseResult> CloseAsync(UpdateBlocker blocker, bool force,
        Func<UpdateBlocker, bool, Task<UpdateBlockerCloseResult>> close)
    {
        if (!_groups.TryGetValue(Key(blocker), out var group)) _groups[Key(blocker)] = group = new();
        group.Seen.Add((blocker.Pid, blocker.Started));
        blocker.CloseResult = null;
        blocker.State = UpdateBlockerState.Closing;
        try
        {
            var result = await close(blocker, force);
            blocker.CloseResult = result;
            blocker.State = result is UpdateBlockerCloseResult.Closed or UpdateBlockerCloseResult.Gone
                ? UpdateBlockerState.Closed : UpdateBlockerState.Failed;
            if (blocker.State == UpdateBlockerState.Closed)
            {
                group.Closed.Add((blocker.Pid, blocker.Started));
            }
            return result;
        }
        catch { blocker.State = UpdateBlockerState.Failed; throw; }
    }

    /// <summary>Un maximum de trois nouvelles générations par groupe, uniquement après fermeture réussie.</summary>
    public IReadOnlyList<UpdateBlocker> Observe(UpdateBlockerScan scan)
    {
        var retry = new List<UpdateBlocker>();
        foreach (var candidates in scan.Blockers.GroupBy(Key, StringComparer.OrdinalIgnoreCase))
        {
            if (!_groups.TryGetValue(candidates.Key, out var group) || group.Closed.Count == 0 || !group.Authorized) continue;
            var renewed = candidates.Where(b => b.Started > 0 && !group.Seen.Contains((b.Pid, b.Started))).ToArray();
            foreach (var blocker in candidates)
                if (group.Relaunched.TryGetValue((blocker.Pid, blocker.Started), out var limited))
                {
                    blocker.RelaunchedBy = string.IsNullOrWhiteSpace(blocker.ParentName) ? UpdateTexts.T("Update_UnknownProgram") : blocker.ParentName;
                    blocker.RespawnAttempt = limited.Attempt;
                    blocker.RespawnLimitReached = limited.Limited;
                }
            foreach (var blocker in renewed)
            {
                blocker.RelaunchedBy = string.IsNullOrWhiteSpace(blocker.ParentName) ? UpdateTexts.T("Update_UnknownProgram") : blocker.ParentName;
                blocker.Selected = true;
                blocker.RespawnAttempt = Math.Min(3, group.Retries + 1);
                blocker.RespawnLimitReached = group.Retries >= 3;
                group.Relaunched[(blocker.Pid, blocker.Started)] = (blocker.RespawnLimitReached, blocker.RespawnAttempt);
                if (!blocker.RespawnLimitReached) retry.Add(blocker);
            }
            if (renewed.Length > 0 && group.Retries < 3) group.Retries++;
        }
        return retry;
    }
}
