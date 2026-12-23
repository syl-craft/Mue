using System.Globalization;

namespace Mue.Tests;

public sealed class UpdateInstallationPresentationTests
{
    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    public void EveryPhaseHasTranslatedParameterizedTextAndBoundedProgress(string language)
    {
        var culture = CultureInfo.CurrentUICulture; var name = UpdateTexts.AppName;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language); UpdateTexts.Configure(null); UpdateTexts.AppName = "Notebook";
            foreach (var phase in Enum.GetValues<UpdateInstallationPhase>())
            {
                var p = new UpdateInstallationPresentation(phase, "8.2", "9.4", Closed: 3, Selected: 6, Total: 6);
                foreach (var text in new[] { p.Title, p.Explanation, p.Eyebrow, p.BusyLabel }.Concat(p.Steps.Select(s => s.Label)))
                { Assert.DoesNotContain("[", text); Assert.DoesNotContain("{", text); Assert.DoesNotContain("DockPad", text); }
                Assert.InRange(p.Progress, 0, 1); Assert.InRange(p.BarProgress, 0, 1);
            }
            Assert.Contains("Notebook v9.4", new UpdateInstallationPresentation(UpdateInstallationPhase.Succeeded, "8.2", "9.4").Title);
            Assert.Equal("v8.2 → v9.4", new UpdateInstallationPresentation(UpdateInstallationPhase.Blockers, "v8.2", "9.4").CenterLabel);
        }
        finally { UpdateTexts.AppName = name; CultureInfo.CurrentUICulture = culture; TestUpdateTexts.Initialize(); }
    }
    [Fact]
    public void ClosingAndInstallationReflectRealMilestones()
    {
        var p = new UpdateInstallationPresentation(UpdateInstallationPhase.Closing, Closed: 3, Selected: 6);
        Assert.Equal(.2, p.Progress); Assert.Equal(.5, p.BarProgress); Assert.Equal("3 / 6", p.BarLabel);
        var install = p with { Phase = UpdateInstallationPhase.Installing, Step = 2 };
        Assert.Equal(.8, install.Progress);
        Assert.Equal(new[] { UpdateInstallationStatus.Done, UpdateInstallationStatus.Done, UpdateInstallationStatus.Working, UpdateInstallationStatus.Waiting }, install.Steps.Select(s => s.Status));
        Assert.Equal(UpdateInstallationStatus.Failed, (install with { StepFailed = true }).Steps[2].Status);
        Assert.Equal(UpdateTexts.T("Install_StepChecked"), (install with { HasIgnoredBlockers = true }).Steps[0].Label);
        Assert.DoesNotContain("%", install.BarLabel); // aucune mesure de copie fournie par le backend
        Assert.Equal(1, (p with { Phase = UpdateInstallationPhase.Succeeded }).Progress);
        Assert.Equal(0, (p with { Closed = 0, Selected = 0 }).Progress);
    }
    [Fact]
    public void ReasonsCombineAndRowStatesRemainExplicit()
    {
        var b = new UpdateBlocker { Name = "console", Pid = 1, Started = 100, Reason = UpdateBlockerReason.WorkingDirectory | UpdateBlockerReason.OpenFile, RelaunchedBy = "supervisor", RespawnAttempt = 2 };
        Assert.Equal(UpdateInstallationStatus.Relaunched, UpdateInstallationPresentation.Status(b));
        Assert.Equal(UpdateTexts.F("Install_Relaunched", "supervisor", 2), UpdateInstallationPresentation.RowMeta(b));
        var group = Assert.Single(UpdateBlockerGroups.Group([b]));
        Assert.Equal(UpdateTexts.T("Install_ReasonBoth"), UpdateInstallationPresentation.GroupReason(group));
        Assert.Equal("Brush.GroupDirectory", UpdateInstallationPresentation.GroupColor(group));
        b.State = UpdateBlockerState.Closing; Assert.Equal(UpdateInstallationStatus.Working, UpdateInstallationPresentation.Status(b));
        b.State = UpdateBlockerState.Closed; Assert.Equal(UpdateInstallationStatus.Done, UpdateInstallationPresentation.Status(b));
        Assert.Equal(UpdateTexts.T("Install_Closed"), UpdateInstallationPresentation.RowMeta(b));
    }
    [Fact]
    public void HighlightsComeFromExistingParsedNotes()
    {
        var notes = UpdateNotes.Parse("### Title\nParagraph\n- **First** feature\n- Second `feature`\n- 3\n- 4\n- 5\n- 6");
        Assert.Equal(new[] { "First feature", "Second feature", "3", "4", "5" }, UpdateInstallationPresentation.Highlights(notes));
    }
    [Fact]
    public async Task FileReceiptSurvivesRestartWithoutChangingTheLegacyMarker()
    {
        var directory = Path.Combine(Path.GetTempPath(), "mue-presentation-" + Guid.NewGuid());
        var path = Path.Combine(directory, "pending");
        try
        {
            var store = new FileUpdatePendingStore(path); var time = new Clock();
            using (var service = new UpdateService(new FakeUpdateBackend { CurrentVersion = "1.0", Release = new("2.0", "- New feature", new object()) }, new() { PendingStore = store, Time = time }))
            { await service.CheckAsync(); await service.DownloadAsync(); service.Apply(); }
            Assert.Equal("2.0", File.ReadAllText(path)); time.Now = time.Now.AddSeconds(11);
            using var restarted = new UpdateService(new FakeUpdateBackend { CurrentVersion = "2.0" }, new() { PendingStore = new FileUpdatePendingStore(path), Time = time });
            var outcome = restarted.VerifyLaunch(); Assert.Equal(UpdateLaunchResult.Succeeded, outcome.Result);
            Assert.Equal("1.0", outcome.PreviousVersion); Assert.Equal(TimeSpan.FromSeconds(11), outcome.Duration); Assert.Equal("- New feature", outcome.Notes);
            Assert.Same(outcome, restarted.LastLaunch); Assert.Null(store.ExpectedVersion); Assert.Null(store.Installation);
            Assert.Equal(UpdateLaunchResult.None, restarted.VerifyLaunch().Result);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
    [Theory]
    [InlineData("broken")]
    [InlineData("{}")]
    [InlineData("{\"TargetVersion\":\"2.0\"}")]
    public void OldMarkersAndCorruptOptionalMetadataStillVerify(string metadata)
    {
        var directory = Path.Combine(Path.GetTempPath(), "mue-marker-" + Guid.NewGuid()); Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "pending"); File.WriteAllText(path, "2.0"); File.WriteAllText(path + ".installation.json", metadata);
            using var service = new UpdateService(new FakeUpdateBackend { CurrentVersion = "2.0" }, new() { PendingStore = new FileUpdatePendingStore(path) });
            var outcome = service.VerifyLaunch(); Assert.Equal(UpdateLaunchResult.Succeeded, outcome.Result); Assert.Empty(outcome.Notes); Assert.Null(outcome.Duration);
        }
        finally { Directory.Delete(directory, true); }
    }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow; public override DateTimeOffset GetUtcNow() => Now; }
}
