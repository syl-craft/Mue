using System.ComponentModel;
using System.Runtime.Versioning;
using Mue.Velopack;

namespace Mue.Tests;

[SupportedOSPlatform("windows")]
public sealed class WorkingDirectoryTests
{
    [Theory]
    [InlineData(@"C:\DockPad\current", true)]
    [InlineData(@"C:\DockPad\current\tools", true)]
    [InlineData(@"C:\DockPad\current2", false)]
    [InlineData(@"C:\other", false)]
    public void ExternalImagesBecomeBlockersOnlyForTheRequestedDirectory(string directory, bool expected)
    {
        var reader = new Reader(directory);
        var result = WindowsUpdateBlockerFinder.InspectProcess(new ProcessInfo(),
            UpdateBlockerQuery.ForDirectory(@"C:\DockPad\current"), new ProgramClassifier(), null, reader);
        Assert.Equal(expected, result != null);
        Assert.Equal((42, 100L), reader.Identity);
        if (result != null)
        {
            Assert.Equal(UpdateBlockerReason.WorkingDirectory, result.Reason);
            Assert.True(result.Selected);
        }
    }

    [Fact]
    public void AccessFailuresAreOptionalAndIdentityStillWins()
    {
        var query = UpdateBlockerQuery.ForDirectory(@"C:\DockPad\current");
        Assert.Null(WindowsUpdateBlockerFinder.InspectProcess(new ProcessInfo(), query, new ProgramClassifier(), null, new Reader(null)));
        Assert.Null(WindowsUpdateBlockerFinder.InspectProcess(new ProcessInfo(), query, new ProgramClassifier(), null, new Reader(null, true)));
        var reader = new Reader(@"C:\DockPad\current");
        var stale = new UpdateBlocker { Pid = 42, Started = 99 };
        var result = WindowsUpdateBlockerFinder.InspectProcess(new ProcessInfo(), query, new ProgramClassifier(), stale, reader);
        Assert.True(result!.Unavailable);
        Assert.Null(reader.Identity);
    }

    [Fact]
    public void WorkingDirectoryCannotBeDelegatedToAnInstallerThatOnlyChecksImages()
    {
        var blocker = new UpdateBlocker { Pid = 42, Started = 100, Reason = UpdateBlockerReason.WorkingDirectory };
        Assert.True(UpdateBlockers.HasUnacceptedBlockers([blocker], UpdateShutdownBehavior.Kill, new HashSet<(int, long)> { (42, 100) }));
    }

    [Fact]
    [Trait("Category", "RealMachine")]
    public void NativeReaderChecksIdentityAndReadsTheCurrentProcess()
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        var reader = new WindowsProcessWorkingDirectoryReader();
        if (System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture != System.Runtime.InteropServices.Architecture.X64) return;
        Assert.True(UpdatePaths.IsWithin(reader.Read(process.Id, process.StartTime.ToFileTimeUtc())!, Environment.CurrentDirectory));
        var metadata = WindowsProcessWorkingDirectoryReader.ReadMetadata(process.Id);
        Assert.NotNull(metadata);
        Assert.False(string.IsNullOrEmpty(metadata.CommandLine));
        Assert.False(string.IsNullOrEmpty(metadata.Image));
        Assert.True(metadata.ParentPid > 0);
        Assert.Null(reader.Read(process.Id, 1));
        Assert.Null(reader.Read(int.MaxValue, 1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Category", "RealMachine")]
    public void ScanFindsAnExternalConsoleWhoseWorkingDirectoryLocksTheInstallation(bool wow64)
    {
        if (!OperatingSystem.IsWindows() || System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture != System.Runtime.InteropServices.Architecture.X64) return;
        var executable = Path.Combine(wow64 ? Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\SysWOW64" : Environment.SystemDirectory, "cmd.exe");
        if (!File.Exists(executable)) return;
        var root = Path.Combine(Path.GetTempPath(), "mue-external-cwd-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        System.Diagnostics.Process? process = null;
        try
        {
            process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(executable, "/d /c pause")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, WorkingDirectory = root });
            Assert.NotNull(process);
            var finder = new WindowsUpdateBlockerFinder();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var scan = finder.Find(UpdateBlockerQuery.ForDirectory(root), new ProgramClassifier());
            var blocker = Assert.Single(scan.Blockers, b => b.Pid == process.Id);
            Assert.True(blocker.Reason.HasFlag(UpdateBlockerReason.WorkingDirectory));
            Assert.False(blocker.Reason.HasFlag(UpdateBlockerReason.Image));
            Assert.Equal(process.StartTime.ToFileTimeUtc(), blocker.Started);
            var processes = System.Diagnostics.Process.GetProcesses();
            try { Output.WriteLine($"Scan enrichi ({processes.Length} processus, WOW64={wow64}) : {watch.ElapsedMilliseconds} ms"); }
            finally { foreach (var item in processes) item.Dispose(); }
        }
        finally
        {
            if (process != null) { if (!process.HasExited) { process.Kill(); process.WaitForExit(); } process.Dispose(); }
            Directory.Delete(root);
        }
    }

    private readonly Xunit.Abstractions.ITestOutputHelper Output;
    public WorkingDirectoryTests(Xunit.Abstractions.ITestOutputHelper output) => Output = output;

    private sealed class Reader(string? directory, bool fail = false) : IProcessWorkingDirectoryReader
    {
        public (int, long)? Identity;
        public string? Read(int pid, long started) { Identity = (pid, started); return fail ? throw new Win32Exception(5) : directory; }
    }
    private sealed class ProcessInfo : WindowsUpdateBlockerFinder.IProcessInspection
    {
        public int Id => 42;
        public string FileName => @"C:\Tools\FarmDeck.exe";
        public long Started => 100;
        public string Name => "FarmDeck";
        public bool HasExited => false;
    }
}

public sealed class RollbackDiagnosisTests
{
    [Theory]
    [InlineData("Failed to wait for process (42) to exit (Accès refusé)… Continuing...", UpdateRollbackCause.Unknown)]
    [InlineData("Checking for running processes in: C:\\DockPad\nInspected 1028 running processes…, 0 matched directory\nBacking up current dir…\nRetrying operation in 1000ms… (os error 32, fichier utilisé par un autre processus)\nApply error: … one or more running processes prevented it", UpdateRollbackCause.FilesInUse)]
    [InlineData("Apply error: one or more running processes prevented it", UpdateRollbackCause.FilesInUse)]
    [InlineData("Apply error: disk full", UpdateRollbackCause.InstallerError)]
    [InlineData("os error 32\nChecking for running processes in: C:\\DockPad\nApply error: disk full", UpdateRollbackCause.InstallerError)]
    [InlineData(null, UpdateRollbackCause.Unknown)]
    public void RealLogExcerptsDistinguishTheApplyErrorFromTheWaitWarning(string? tail, UpdateRollbackCause cause) =>
        Assert.Equal(cause, UpdateRollbackLog.Analyze(tail));

    [Fact]
    public async Task DiagnosisSurvivesVerifyLaunchAndToleratesAnUnreadableLogAndFailedScan()
    {
        var backend = new Backend();
        var pending = new MemoryUpdatePendingStore { ExpectedVersion = "1.35.2" };
        using var service = new UpdateService(backend, new() { PendingStore = pending });
        Assert.Equal(UpdateLaunchResult.RolledBack, service.VerifyLaunch().Result);
        Assert.Null(pending.ExpectedVersion);
        var host = new DiagnosisHost();
        var diagnosis = await service.GetRollbackDiagnosisAsync(host);
        Assert.Equal(UpdateRollbackCause.FilesInUse, diagnosis!.Cause);
        Assert.Single(diagnosis.Scan.Blockers);
        Assert.Equal("1.35.2", diagnosis.Launch.ExpectedVersion);
        backend.Fail = host.Fail = true;
        diagnosis = await service.GetRollbackDiagnosisAsync(host);
        Assert.Equal(UpdateRollbackCause.Unknown, diagnosis!.Cause);
        Assert.True(diagnosis.ScanFailed);
        Assert.Empty(host.Calls);
    }

    [Fact]
    public async Task SuccessAndOrdinaryLaunchDoNotReadLogOrScan()
    {
        foreach (var expected in new[] { null, "1.35.0" })
        {
            var backend = new Backend();
            using var service = new UpdateService(backend, new() { PendingStore = new MemoryUpdatePendingStore { ExpectedVersion = expected } });
            Assert.Null(await service.GetRollbackDiagnosisAsync(new DiagnosisHost { Fail = true }));
            Assert.Equal(0, backend.Reads);
        }
    }

    [Fact]
    public async Task ASilentLogProviderCannotHoldStartupOpenAndCancellationIsPreserved()
    {
        var never = new TaskCompletionSource<string?>();
        var backend = new Backend { ReadOverride = () => never.Task };
        using var service = new UpdateService(backend, new() { PendingStore = new MemoryUpdatePendingStore { ExpectedVersion = "1.35.2" } });
        var diagnosis = await service.GetRollbackDiagnosisAsync(new DiagnosisHost()).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(UpdateRollbackCause.Unknown, diagnosis!.Cause);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetRollbackDiagnosisAsync(new DiagnosisHost(), cancellation.Token));
        never.SetResult(null);
    }

    [Fact]
    public async Task TailReadIsBoundedAndToleratesAMissingOrLockedLog()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, new string('x', 100000) + "\nApply error: os error 32");
            var tail = await VelopackRollbackLog.ReadFileTailAsync(path);
            Assert.True(tail!.Length <= 65536);
            Assert.Equal(UpdateRollbackCause.FilesInUse, UpdateRollbackLog.Analyze(tail));
            using (var locked = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.Null(await VelopackRollbackLog.ReadFileTailAsync(path));
        }
        finally { File.Delete(path); }
        Assert.Null(await VelopackRollbackLog.ReadFileTailAsync(path));
        if (OperatingSystem.IsWindows()) Assert.EndsWith(Path.Combine("velopack", "velopack_DockPad.log"), VelopackRollbackLog.GetPath("DockPad"));
        Assert.Null(VelopackRollbackLog.GetPath("../bad"));
    }

    private sealed class Backend : IUpdateBackend, IUpdateRollbackLog
    {
        public bool Fail;
        public int Reads;
        public Func<Task<string?>>? ReadOverride;
        public bool IsInstalled => true;
        public string CurrentVersion => "1.35.0";
        public string ContentDirectory => Path.GetTempPath();
        public Task<UpdateRelease?> CheckAsync(CancellationToken token) => Task.FromResult<UpdateRelease?>(null);
        public Task DownloadAsync(UpdateRelease release, Action<int> progress, CancellationToken token) => Task.CompletedTask;
        public void Apply(UpdateRelease release) => throw new InvalidOperationException();
        public Task<string?> ReadTailAsync(CancellationToken token = default) { Reads++; return ReadOverride?.Invoke() ?? (Fail ? throw new IOException() : Task.FromResult<string?>("Apply error: os error 32")); }
    }
}

internal sealed class DiagnosisHost : IUpdateDialogHost, IUpdateBlockerFinder
{
    public bool Fail;
    public List<string> Calls { get; } = [];
    public UpdateBlockerScan Find(UpdateBlockerQuery query, IUpdateBlockerClassifier classifier, bool enrich = true) => Fail ? throw new IOException() : new([new() { Pid = 42 }]);
    public Task<UpdateBlockerCloseResult> CloseAsync(UpdateBlocker blocker, bool force, CancellationToken token = default) => throw new InvalidOperationException();
    public Task<UpdatePreparationCheck> CheckAsync(object owner, CancellationToken token) { Calls.Add("check"); return Task.FromResult(new UpdatePreparationCheck(true)); }
    public Task<bool> PrepareAsync(object owner, CancellationToken token) { Calls.Add("prepare"); return Task.FromResult(true); }
    public void BeforeApply() => Calls.Add("before");
    public void ApplyFailed() => Calls.Add("failed");
    public void ExitAfterApply() => Calls.Add("exit");
    public bool IsExiting => false;
    public void ShowError(string message, object owner) => Calls.Add("error");
    public IUpdateLog Log => new SilentUpdateLog();
    public IUpdateBlockerClassifier Classifier => new ProgramClassifier();
    public IUpdateBlockerFinder Finder => this;
    public string ReleasePage(string version) => "";
    public string LatestReleasePage => "";
}

[CollectionDefinition("CurrentDirectory", DisableParallelization = true)]
public class CurrentDirectoryCollection { }

[Collection("CurrentDirectory")]
public sealed class LeaveInstallDirectoryTests
{
    [Fact]
    public void LeavesOnlyTheInstallationDirectoryAndItsChildren()
    {
        var previous = Environment.CurrentDirectory;
        var root = Path.Combine(Path.GetTempPath(), "mue-cwd-" + Guid.NewGuid());
        Directory.CreateDirectory(Path.Combine(root, "current", "tools"));
        try
        {
            Environment.CurrentDirectory = Path.Combine(root, "current", "tools");
            Assert.True(UpdatePaths.LeaveInstallDirectory(Path.Combine(root, "current")));
            Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.CurrentDirectory);
            Assert.False(UpdatePaths.LeaveInstallDirectory(Path.Combine(root, "current")));
            Environment.CurrentDirectory = root;
            Assert.False(UpdatePaths.LeaveInstallDirectory(Path.Combine(root, "current")));
            Assert.Equal(root, Environment.CurrentDirectory);
        }
        finally { Environment.CurrentDirectory = previous; Directory.Delete(root, true); }
    }
}
