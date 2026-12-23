using System.Text;

namespace Mue.Velopack;

/// <summary>Le journal Windows est identifié par l'AppId Velopack, jamais par le titre traduit de l'appli.</summary>
public static class VelopackRollbackLog
{
    public static string? GetPath(string? appId) => !OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(appId)
        || appId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? null
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "velopack", $"velopack_{appId}.log");

    public static async Task<string?> ReadTailAsync(string? appId, CancellationToken token = default)
    {
        var path = GetPath(appId);
        return path == null ? null : await ReadFileTailAsync(path, token).ConfigureAwait(false);
    }
    internal static async Task<string?> ReadFileTailAsync(string path, CancellationToken token = default)
    {
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                4096, FileOptions.Asynchronous);
            stream.Seek(Math.Max(0, stream.Length - 65536), SeekOrigin.Begin);
            var bytes = new byte[65536];
            var count = 0;
            while (count < bytes.Length)
            {
                var read = await stream.ReadAsync(bytes.AsMemory(count), token).ConfigureAwait(false);
                if (read == 0) break;
                count += read;
            }
            return Encoding.UTF8.GetString(bytes, 0, count);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
}
