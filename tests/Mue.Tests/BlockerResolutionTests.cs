namespace Mue.Tests;

public sealed class BlockerResolutionTests
{
    private static UpdateBlocker Relay(int pid, long? started = null) => new()
    { Pid = pid, Started = started ?? pid * 100, Name = "DockPad", IsRelay = true, ParentName = "Codex" };
    private static Task<UpdateBlockerCloseResult> Closed(UpdateBlocker _, bool force) => Task.FromResult(UpdateBlockerCloseResult.Closed);

    [Fact]
    public async Task ExistingUncheckedIdentitiesAndPartiallySelectedGroupsAreNeverAutoClosed()
    {
        var resolution = new UpdateBlockerResolution();
        var selected = Relay(1);
        var ignored = Relay(2);
        ignored.Selected = false;
        resolution.AuthorizeGroups([selected, ignored], [selected]);
        await resolution.CloseAsync(selected, false, Closed);
        Assert.Empty(resolution.Observe(new([ignored, Relay(3)])));
        Assert.False(ignored.Selected);
    }

    [Fact]
    public async Task ClosesThreeNewGenerationsThenExplainsTheParentWithoutAnEndlessLoop()
    {
        var resolution = new UpdateBlockerResolution();
        await resolution.CloseAsync(Relay(1), false, Closed);
        for (var generation = 2; generation <= 4; generation++)
        {
            var renewed = Relay(generation);
            Assert.Same(renewed, Assert.Single(resolution.Observe(new([renewed]))));
            Assert.Equal("Codex", renewed.RelaunchedBy);
            Assert.False(renewed.RespawnLimitReached);
            await resolution.CloseAsync(renewed, false, Closed);
        }
        var last = Relay(5);
        Assert.Empty(resolution.Observe(new([last])));
        Assert.True(last.RespawnLimitReached);
        Assert.Contains("Codex", last.RelaunchText);
        Assert.True(UpdateBlockers.HasUnacceptedBlockers([last], UpdateShutdownBehavior.Kill, new HashSet<(int, long)> { (5, 500) }));
        Assert.Empty(resolution.Observe(new([Relay(5)])));
    }

    [Fact]
    public async Task UnselectedGroupsAndFailedClosuresNeverAuthorizeAutomaticClosing()
    {
        var resolution = new UpdateBlockerResolution();
        Assert.Empty(resolution.Observe(new([Relay(2)])));
        var original = Relay(1);
        await resolution.CloseAsync(original, false, (_, _) => Task.FromResult(UpdateBlockerCloseResult.AccessDenied));
        Assert.Equal(UpdateBlockerState.Failed, original.State);
        Assert.Empty(resolution.Observe(new([Relay(2)])));
        await resolution.CloseAsync(original, false, Closed);
        Assert.Empty(resolution.Observe(new([original])));
        Assert.Empty(resolution.Observe(new([new() { Pid = 3, Started = 300, Name = "FarmDeck" }])));
        Assert.Empty(resolution.Observe(new([Relay(3, 0)])));
        Assert.Single(resolution.Observe(new([Relay(1, 200)]))); // PID réutilisé : nouvelle identité, contrôlée par le finder.
    }

    [Fact]
    public async Task ExposesClosingThenClosedAndFailureForAnimationAndAccessibleFeedback()
    {
        var resolution = new UpdateBlockerResolution();
        var blocker = Relay(1);
        var pending = new TaskCompletionSource<UpdateBlockerCloseResult>();
        var work = resolution.CloseAsync(blocker, false, (_, _) => pending.Task);
        Assert.Equal(UpdateBlockerState.Closing, blocker.State);
        pending.SetResult(UpdateBlockerCloseResult.Closed);
        await work;
        Assert.Equal(UpdateBlockerState.Closed, blocker.State);
        Assert.NotEmpty(blocker.StatusText);
        await Assert.ThrowsAsync<IOException>(() => resolution.CloseAsync(blocker, true, (_, _) => throw new IOException()));
        Assert.Equal(UpdateBlockerState.Failed, blocker.State);
    }
}
