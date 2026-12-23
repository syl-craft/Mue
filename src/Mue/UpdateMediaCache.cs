using System.Net.Http;
using System.Security.Cryptography;

namespace Mue;

/// <summary>Cache HTTPS atomique ; aucun accès réseau ni disque sur le thread d’interface.</summary>
public sealed class UpdateMediaCache
{
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
    public static string DefaultDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        string.Concat(UpdateTexts.AppName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)), "Mue", "media");
    public string DirectoryPath { get; }
    private readonly HttpClient _http;
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(15);
    public long MaximumBytes { get; init; } = 20 * 1024 * 1024;
    public UpdateMediaCache(string? directory = null, HttpClient? http = null) { DirectoryPath = directory ?? DefaultDirectory; _http = http ?? Http; }
    public string FilePath(string url) => Path.Combine(DirectoryPath, Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(url))) + ".media");
    public Task<string?> GetAsync(string url, CancellationToken token = default) => Task.Run(async () =>
    {
        if (!UpdateNotes.SafeLink(url)) return null;
        var file = FilePath(url); string? temporary = null;
        try
        {
            if (File.Exists(file) && new FileInfo(file).Length is > 0 && new FileInfo(file).Length <= MaximumBytes) return file;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(Timeout);
            var current = new Uri(url);
            HttpResponseMessage? response = null;
            try
            {
                for (var redirect = 0; redirect < 6; redirect++)
                {
                    response = await _http.GetAsync(current, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                    if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
                    {
                        current = new Uri(current, location); response.Dispose(); response = null;
                        if (!UpdateNotes.SafeLink(current.AbsoluteUri)) return null;
                        continue;
                    }
                    break;
                }
                if (response == null || !response.IsSuccessStatusCode || response.RequestMessage?.RequestUri?.Scheme == "http" || response.Content.Headers.ContentLength > MaximumBytes) return null;
                Directory.CreateDirectory(DirectoryPath); temporary = file + "." + Guid.NewGuid().ToString("N");
                await using (var input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false))
                await using (var output = File.Create(temporary))
                {
                    var buffer = new byte[81920]; long total = 0; int read;
                    while ((read = await input.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
                    { total += read; if (total > MaximumBytes) return null; await output.WriteAsync(buffer.AsMemory(0, read), timeout.Token).ConfigureAwait(false); }
                    if (total == 0) return null;
                }
                File.Move(temporary, file, true); return file;
            }
            finally { response?.Dispose(); }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException) { return null; }
        finally { if (temporary != null) { try { File.Delete(temporary); } catch (IOException) { } } }
    }, CancellationToken.None);
}
