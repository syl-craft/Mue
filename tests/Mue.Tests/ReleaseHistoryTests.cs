using System.Net;
using Mue.Velopack;
namespace Mue.Tests;
public sealed class ReleaseHistoryTests
{
    [Fact]
    public void DockPadChangelogKeepsRealTextAndAccumulatesOnlyNewVersions()
    {
        var versions = UpdateHistory.ParseChangelog(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "DockPad-1.36.md")));
        var history = new UpdateHistory(versions, "1.36.0", "1.35.0");
        Assert.Equal(5, history.Versions.Count); Assert.Equal(4, history.NewsCount); Assert.Equal(6, history.FixCount);
        Assert.Equal(4, history.InstalledNotes.NewsCount); Assert.Equal(new DateOnly(2026, 12, 23), history.InstalledNotes.Date);
        Assert.Equal("Créer une tuile en une saisie", history.InstalledNotes.Blocks.First(b => b.Kind == UpdateNoteKind.Bullet).Title);
        Assert.Contains(versions[3].Parse().Blocks.SelectMany(b => b.Inlines), i => i.Kind == UpdateInlineKind.Code && i.Text == "DockPad.exe --mcp");
        Assert.False(history.IsNew(versions[4]));
    }
    [Fact]
    public void ImagesFollowTheirBulletAndUnsafeLinksAreInert()
    {
        var notes = UpdateNotes.Parse("### Nouveautés\n- **Un titre.** Du `code` et [un lien](https://example.test/a). ![En ligne](https://example.test/a.png)\n\n![Animation](https://example.test/demo.GIF?raw=1)\n\n- **Deux.** ![non](file:///a) [non](javascript:alert(1))");
        var first = notes.Blocks[1]; Assert.Equal(2, first.Media.Count); Assert.True(first.Media[1].IsGif); Assert.Equal("Animation", first.Media[1].Alt);
        Assert.Contains(first.Inlines, i => i.Kind == UpdateInlineKind.Link && i.Url == "https://example.test/a");
        Assert.Empty(notes.Blocks[2].Media); Assert.All(notes.Blocks[2].Inlines, i => Assert.Null(i.Url));
    }
    [Theory]
    [InlineData("1.9.0", "1.10.0", -1)] [InlineData("v1.0.0", "1.0.0+build", 0)]
    [InlineData("1.0.0-beta.2", "1.0.0-beta.11", -1)] [InlineData("1.0.0-rc", "1.0.0", -1)]
    public void VersionOrderingIsSemantic(string a, string b, int sign) => Assert.Equal(sign, Math.Sign(UpdateHistory.Compare(a, b)));
    [Fact]
    public async Task HistorySurvivesRestartAndSourceFailure()
    {
        var pending = new MemoryUpdatePendingStore(); var source = new NotesSource();
        var backend = new FakeUpdateBackend { Release = new("2.0.0", "### Nouveautés\n- **Cible.** Texte", new()) };
        using (var service = new UpdateService(backend, new() { PendingStore = pending, NotesSource = source }))
        { await service.CheckAsync(); await service.DownloadAsync(); service.Apply(); }
        backend.CurrentVersion = "2.0.0"; source.Fail = true;
        using var restarted = new UpdateService(backend, new() { PendingStore = pending, NotesSource = source });
        var launch = restarted.VerifyLaunch(); var history = await restarted.GetHistoryAsync(launch);
        Assert.Equal(2, history.Versions.Count); Assert.Equal(1, history.NewsCount); Assert.Equal(1, history.FixCount);
        Assert.Null(pending.Installation);
        Assert.Empty((await restarted.GetHistoryAsync(new(UpdateLaunchResult.Succeeded, "2.0.0", "2.0.0"))).Versions);
    }
    [Fact]
    public async Task VelopackFeedCarriesMarkdownForEveryFullVersion()
    {
        var backend = new VelopackBackend(new("https://github.com/example/app"));
        backend.RememberFeed("""{"Assets":[{"Version":"1.0.0","Type":"Full","NotesMarkdown":"### Nouveautés\n- Une"},{"Version":"1.1.0","Type":"Full","NotesMarkdown":"### Corrections\n- Deux"},{"Version":"1.1.0","Type":"Delta","NotesMarkdown":"ignored"}]}""");
        backend.RememberFeed("{\"Assets\":42}"); backend.RememberFeed("{\"Assets\":[{\"Version\":42,\"NotesMarkdown\":true}]}");
        var notes = await backend.GetNotesAsync(); Assert.Equal(2, notes.Count); Assert.DoesNotContain(notes, n => n.Markdown == "ignored");
    }
    private sealed class NotesSource : IUpdateNotesSource
    {
        public bool Fail;
        public Task<IReadOnlyList<UpdateVersionNotes>> GetNotesAsync(CancellationToken token = default) => Fail ? throw new IOException("offline") : Task.FromResult<IReadOnlyList<UpdateVersionNotes>>([new("1.5.0", "### Corrections\n- Ancienne correction")]);
    }
}
public sealed class MediaCacheTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mue-media-" + Guid.NewGuid());
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
    [Fact]
    public async Task ReusesDiskCacheOfflineAndRejectsNonHttps()
    {
        var handler = new Handler(); using var http = new HttpClient(handler); var cache = new UpdateMediaCache(_root, http);
        Assert.Null(await cache.GetAsync("http://example.test/a")); Assert.Equal(0, handler.Requests);
        var file = await cache.GetAsync("https://example.test/a"); Assert.NotNull(file);
        handler.Offline = true; Assert.Equal(file, await new UpdateMediaCache(_root, http).GetAsync("https://example.test/a")); Assert.Equal(1, handler.Requests);
        Assert.Null(await cache.GetAsync("https://example.test/absent")); Assert.Single(Directory.GetFiles(_root));
    }
    [Fact]
    public async Task EnforcesSizeTimeoutAndRedirectSchemeWithoutTemporaryFiles()
    {
        var handler = new Handler(); using var http = new HttpClient(handler);
        Assert.Null(await new UpdateMediaCache(_root, http) { MaximumBytes = 2 }.GetAsync("https://example.test/a"));
        handler.Redirect = true; Assert.Null(await new UpdateMediaCache(_root, http).GetAsync("https://example.test/a"));
        handler.Redirect = false; handler.Hold = true;
        Assert.Null(await new UpdateMediaCache(_root, http) { Timeout = TimeSpan.FromMilliseconds(20) }.GetAsync("https://example.test/a"));
        Assert.True(!Directory.Exists(_root) || Directory.GetFiles(_root).Length == 0);
    }
    private sealed class Handler : HttpMessageHandler
    {
        public int Requests; public bool Offline, Redirect, Hold;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests++; if (Offline) throw new HttpRequestException("offline"); if (Hold) await Task.Delay(-1, token);
            if (Redirect) return new(HttpStatusCode.Redirect) { Headers = { Location = new Uri("http://example.test/unsafe") } };
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) };
        }
    }
}
