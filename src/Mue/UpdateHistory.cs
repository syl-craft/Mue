namespace Mue;

/// <summary>Source facultative substituable par l’application (CHANGELOG embarqué, serveur privé…).</summary>
public interface IUpdateNotesSource
{
    Task<IReadOnlyList<UpdateVersionNotes>> GetNotesAsync(CancellationToken token = default);
}
public sealed record UpdateVersionNotes(string Version, string Markdown)
{
    public UpdateNotes Parse() => UpdateNotes.Parse(Markdown);
}
public sealed class UpdateHistory
{
    public IReadOnlyList<UpdateVersionNotes> Versions { get; }
    public string? PreviousVersion { get; }
    public string InstalledVersion { get; }
    public UpdateHistory(IEnumerable<UpdateVersionNotes> versions, string installedVersion, string? previousVersion)
    {
        InstalledVersion = installedVersion; PreviousVersion = previousVersion;
        Versions = versions.Where(v => !string.IsNullOrWhiteSpace(v.Markdown) && Compare(v.Version, installedVersion) <= 0)
            .DistinctBy(v => v.Version.TrimStart('v')).OrderByDescending(v => v.Version, Comparer<string>.Create(Compare)).ToArray();
    }
    public bool IsNew(UpdateVersionNotes version) => PreviousVersion == null ? Compare(version.Version, InstalledVersion) == 0 : Compare(version.Version, PreviousVersion) > 0;
    public int NewsCount => Versions.Where(IsNew).Sum(v => v.Parse().NewsCount);
    public int FixCount => Versions.Where(IsNew).Sum(v => v.Parse().FixCount);
    public UpdateNotes InstalledNotes => Versions.FirstOrDefault(v => Compare(v.Version, InstalledVersion) == 0)?.Parse() ?? UpdateNotes.Parse("");
    public static IReadOnlyList<UpdateVersionNotes> ParseChangelog(string markdown)
    {
        markdown = markdown.Replace("\r", "");
        var matches = UpdateNotes.ReleaseHeading.Matches(markdown);
        return matches.Select((m, i) => new UpdateVersionNotes(m.Groups[1].Value, markdown[m.Index..(i + 1 < matches.Count ? matches[i + 1].Index : markdown.Length)])).ToArray();
    }
    public static int Compare(string a, string b)
    {
        static (Version Version, string? Pre) Split(string value)
        {
            var parts = value.TrimStart('v').Split('+')[0].Split('-', 2);
            return (Version.TryParse(parts[0], out var version) ? version : new Version(0, 0), parts.Length > 1 ? parts[1] : null);
        }
        var x = Split(a); var y = Split(b);
        var result = x.Version.CompareTo(y.Version); if (result != 0) return result;
        if (x.Pre == y.Pre) return 0;
        if (x.Pre == null) return 1; if (y.Pre == null) return -1;
        var xp = x.Pre.Split('.'); var yp = y.Pre.Split('.');
        for (var i = 0; i < Math.Min(xp.Length, yp.Length); i++)
        {
            var xn = int.TryParse(xp[i], out var xv); var yn = int.TryParse(yp[i], out var yv);
            result = xn && yn ? xv.CompareTo(yv) : xn != yn ? xn ? -1 : 1 : string.CompareOrdinal(xp[i], yp[i]);
            if (result != 0) return result;
        }
        return xp.Length.CompareTo(yp.Length);
    }
}
