namespace Mue;

public enum UpdateRollbackCause { Unknown, FilesInUse, InstallerError }

/// <summary>Informations facultatives d'un backend ; le cœur ne dépend pas de Velopack.</summary>
public interface IUpdateRollbackLog
{
    Task<string?> ReadTailAsync(CancellationToken token = default);
}

public sealed record UpdateRollbackDiagnosis(UpdateLaunchOutcome Launch, UpdateRollbackCause Cause,
    UpdateBlockerScan Scan, bool ScanFailed = false)
{
    public string Heading => UpdateTexts.F("Update_RollbackTitle", Launch.ExpectedVersion);
    public string Explanation => UpdateTexts.T(Cause == UpdateRollbackCause.FilesInUse ? "Update_RollbackFilesInUse"
        : Cause == UpdateRollbackCause.InstallerError ? "Update_RollbackInstallerError" : "Update_RollbackUnknown");
}

public static class UpdateRollbackLog
{
    /// <summary>Ne retient que la dernière tentative, pour ne pas attribuer une ancienne erreur au retour arrière.</summary>
    public static UpdateRollbackCause Analyze(string? tail)
    {
        if (string.IsNullOrWhiteSpace(tail)) return UpdateRollbackCause.Unknown;
        var start = tail.LastIndexOf("Checking for running processes in:", StringComparison.OrdinalIgnoreCase);
        if (start >= 0) tail = tail[start..];
        if (tail.Contains("os error 32", StringComparison.OrdinalIgnoreCase)
            || tail.Contains("running processes prevented it", StringComparison.OrdinalIgnoreCase)) return UpdateRollbackCause.FilesInUse;
        return tail.Contains("Apply error:", StringComparison.OrdinalIgnoreCase) ? UpdateRollbackCause.InstallerError : UpdateRollbackCause.Unknown;
    }
}
