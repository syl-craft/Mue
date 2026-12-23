namespace Mue;

public enum UpdateLaunchResult { None, Succeeded, RolledBack }

public sealed record UpdateLaunchOutcome(UpdateLaunchResult Result, string? ExpectedVersion, string CurrentVersion)
{
    public string? PreviousVersion { get; init; }
    public TimeSpan? Duration { get; init; }
    public string Notes { get; init; } = "";
    public IReadOnlyList<UpdateVersionNotes> History { get; init; } = [];
}

public sealed record UpdateInstallationReceipt(string PreviousVersion, string TargetVersion, DateTimeOffset StartedAt, string Notes)
{
    public IReadOnlyList<UpdateVersionNotes> History { get; init; } = [];
}

/// <summary>Extension facultative du marqueur existant pour la confirmation après redémarrage.</summary>
public interface IUpdateInstallationStore
{
    UpdateInstallationReceipt? Installation { get; set; }
}

public interface IUpdatePendingStore
{
    string? ExpectedVersion { get; set; }
}

public sealed class MemoryUpdatePendingStore : IUpdatePendingStore, IUpdateInstallationStore
{
    public string? ExpectedVersion { get; set; }
    public UpdateInstallationReceipt? Installation { get; set; }
}

public sealed class FileUpdatePendingStore(string path) : IUpdatePendingStore, IUpdateInstallationStore
{
    private readonly string _path = Path.GetFullPath(path);
    // Fichier séparé : les marqueurs texte des versions précédentes restent lisibles.
    public UpdateInstallationReceipt? Installation
    {
        get
        {
            try { return System.Text.Json.JsonSerializer.Deserialize<UpdateInstallationReceipt>(File.ReadAllText(_path + ".installation.json")); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (System.Text.Json.JsonException) { return null; }
        }
        set
        {
            var file = _path + ".installation.json";
            if (value == null) { File.Delete(file); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = file + "." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temporary, System.Text.Json.JsonSerializer.Serialize(value));
                File.Move(temporary, file, overwrite: true);
            }
            finally { File.Delete(temporary); }
        }
    }
    public string? ExpectedVersion
    {
        get
        {
            try { return File.ReadAllText(_path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }
        set
        {
            if (value == null) { File.Delete(_path); return; }
            var directory = Path.GetDirectoryName(_path) ?? throw new InvalidOperationException("Missing store directory");
            Directory.CreateDirectory(directory);
            var temporary = Path.Combine(directory, Path.GetRandomFileName());
            try
            {
                File.WriteAllText(temporary, value);
                File.Move(temporary, _path, overwrite: true);
            }
            finally { File.Delete(temporary); }
        }
    }
}
