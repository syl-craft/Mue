namespace Mue;

public static class UpdatePaths
{
    /// <summary>À appeler avant de lancer des enfants : ils n'hériteront plus du dossier d'installation.</summary>
    public static bool LeaveInstallDirectory(string? installDirectory = null)
    {
        try
        {
            if (!IsWithin(Environment.CurrentDirectory, installDirectory ?? AppContext.BaseDirectory)) return false;
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrEmpty(profile)) return false;
            Environment.CurrentDirectory = profile;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    public static bool IsWithin(string path, string directory) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar).Equals(
            Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)
        || Path.GetFullPath(path).StartsWith(Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar)
            + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
