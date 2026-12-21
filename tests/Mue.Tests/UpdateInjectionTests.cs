using Mue.Velopack;

namespace Mue.Tests;

public class UpdateInjectionTests
{
    [Fact]
    public void BackendsDefaultToForcedShutdown()
    {
        IUpdateBackend backend = new StandardBackend();
        using var service = new UpdateService(backend);
        Assert.True(backend.ShutdownBehavior == UpdateShutdownBehavior.Kill);
        Assert.True(service.ShutdownBehavior == UpdateShutdownBehavior.Kill);
        Assert.True(new VelopackBackendOptions("unused").ShutdownBehavior == (OperatingSystem.IsMacOS()
            ? UpdateShutdownBehavior.AskToQuit : UpdateShutdownBehavior.Kill));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ServiceRelaysTheBackendShutdownPolicy(bool forcesShutdown)
    {
        using var service = new UpdateService(new FakeUpdateBackend { ShutdownBehavior = forcesShutdown ? UpdateShutdownBehavior.Kill : UpdateShutdownBehavior.Refuse });
        Assert.Equal(forcesShutdown, service.ShutdownBehavior == UpdateShutdownBehavior.Kill);
    }

    [Fact]
    public void DefaultClassifierHasNoApplicationExclusionsOrRelays()
    {
        var classifier = new ProgramClassifier();
        var result = classifier.Classify(new(@"C:\app\DockPad.exe", UpdateBlockerQuery.ForDirectory(@"C:\app"), "DockPad.exe --mcp",
            "claude.exe", @"C:\bin\claude.exe"));
        Assert.False(result.IsRelay);
        Assert.Equal("DockPad", result.Program);
        Assert.False(classifier.IsIgnored(@"C:\outside\DockPad.exe", UpdateBlockerQuery.ForDirectory(@"C:\app")));
        Assert.False(classifier.IsIgnored(null, UpdateBlockerQuery.ForDirectory(@"C:\app")));
    }

    [Fact]
    public async Task SearchPermissionIsReevaluatedBeforeEveryManualCheck()
    {
        var allowed = false;
        var backend = new FakeUpdateBackend();
        var schedule = new MemoryUpdateSchedule();
        var time = new ManualTime();
        using var service = new UpdateService(backend, new()
        {
            CanSearch = () => allowed, Schedule = schedule, Time = time,
        });

        await service.CheckAsync();
        Assert.Equal(0, backend.Checks);
        Assert.Equal(default, schedule.LastCheck);
        Assert.Equal(UpdateState.Idle, service.State);

        allowed = true;
        await service.CheckAsync();
        Assert.Equal(1, backend.Checks);
        Assert.Equal(time.GetUtcNow(), schedule.LastCheck);

        allowed = false;
        time.Advance(TimeSpan.FromHours(1));
        await service.CheckAsync();
        Assert.Equal(1, backend.Checks);
        Assert.Equal(time.GetUtcNow().AddHours(-1), schedule.LastCheck);
    }

    [Fact]
    public async Task PollingUsesInjectedTimeAndTheSixHourBoundary()
    {
        var time = new ManualTime();
        var backend = new FakeUpdateBackend();
        var schedule = new MemoryUpdateSchedule();
        schedule.RecordCheck(time.GetUtcNow().AddHours(-6).AddSeconds(20));
        using var service = new UpdateService(backend, new() { Schedule = schedule, Time = time });
        service.StartPolling();
        Assert.Equal(TimeSpan.FromSeconds(20), time.LastDelay);

        time.Advance(TimeSpan.FromSeconds(19));
        Assert.Equal(0, backend.Checks);
        time.Advance(TimeSpan.FromSeconds(1));
        await Until(() => time.TimerCount == 2);
        Assert.Equal(1, backend.Checks);
        Assert.Equal(time.GetUtcNow(), schedule.LastCheck);
        Assert.Equal(TimeSpan.FromMinutes(15), time.LastDelay);

        time.Advance(TimeSpan.FromMinutes(15));
        await Until(() => time.TimerCount == 3);
        Assert.Equal(1, backend.Checks);
        for (var cycle = 4; cycle <= 26; cycle++)
        {
            time.Advance(TimeSpan.FromMinutes(15));
            await Until(() => time.TimerCount == cycle);
        }
        Assert.Equal(2, backend.Checks);
        Assert.Equal(time.GetUtcNow(), schedule.LastCheck);
    }

    [Fact]
    public async Task StartupScheduleChecksOnceAfterLaunchEvenWithinSixHours()
    {
        var time = new ManualTime();
        var backend = new FakeUpdateBackend();
        var schedule = new MemoryUpdateSchedule();
        schedule.RecordCheck(time.GetUtcNow().AddMinutes(-5));
        using var service = new UpdateService(backend, new()
        {
            Schedule = schedule, Time = time, AutomaticCheck = AutomaticCheck.AtStartup,
        });
        service.StartPolling();
        Assert.Equal(TimeSpan.FromSeconds(20), time.LastDelay);

        time.Advance(TimeSpan.FromSeconds(20));
        await Until(() => backend.Checks == 1);
        Assert.Equal(time.GetUtcNow(), schedule.LastCheck);

        time.Advance(TimeSpan.FromHours(24));
        await Task.Delay(50);
        Assert.Equal(1, backend.Checks);
        Assert.Equal(1, time.TimerCount);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task StartupScheduleRespectsPermissionAndAutomatic(bool allowed, bool automatic)
    {
        var time = new ManualTime();
        var backend = new FakeUpdateBackend();
        using var service = new UpdateService(backend, new()
        {
            Time = time, CanSearch = () => allowed, AutomaticCheck = AutomaticCheck.AtStartup,
        });
        service.Automatic = automatic;
        service.StartPolling();
        time.Advance(TimeSpan.FromSeconds(20));
        await Task.Delay(50);
        Assert.Equal(0, backend.Checks);
        Assert.Equal(1, time.TimerCount);
    }

    [Fact]
    public async Task PollingRechecksPermissionAndAutomaticOnEachCycle()
    {
        var time = new ManualTime();
        var backend = new FakeUpdateBackend();
        var schedule = new MemoryUpdateSchedule();
        var allowed = false;
        var permissionChecks = 0;
        using var service = new UpdateService(backend, new()
        {
            Schedule = schedule, Time = time, CanSearch = () => { permissionChecks++; return allowed; },
        });
        service.StartPolling();
        time.Advance(TimeSpan.FromSeconds(20));
        await Until(() => time.TimerCount == 2);
        Assert.Equal(1, permissionChecks);
        Assert.Equal(0, backend.Checks);

        allowed = true;
        service.Automatic = false;
        Assert.False(schedule.Automatic);
        time.Advance(TimeSpan.FromMinutes(15));
        await Until(() => time.TimerCount == 3);
        Assert.Equal(2, permissionChecks);
        Assert.Equal(0, backend.Checks);

        service.Automatic = true;
        time.Advance(TimeSpan.FromMinutes(15));
        await Until(() => time.TimerCount == 4);
        Assert.Equal(1, backend.Checks);
        Assert.Equal(4, permissionChecks);
        service.Dispose();
        time.Advance(TimeSpan.FromHours(7));
        Assert.Equal(1, backend.Checks);
    }

    private sealed class StandardBackend : IUpdateBackend
    {
        public bool IsInstalled => false;
        public string CurrentVersion => "1.0.0";
        public string ContentDirectory => "";
        public Task<UpdateRelease?> CheckAsync(CancellationToken token) => throw new NotSupportedException();
        public Task DownloadAsync(UpdateRelease release, Action<int> progress, CancellationToken token) => throw new NotSupportedException();
        public void Apply(UpdateRelease release) => throw new NotSupportedException();
    }

    private static async Task Until(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition()) await Task.Delay(1, timeout.Token);
    }

    private sealed class ManualTime : TimeProvider
    {
        private readonly ManualTimeProvider _time = new();
        private readonly object _gate = new();
        private int _timerCount;
        private TimeSpan _lastDelay;
        public override DateTimeOffset GetUtcNow() => _time.GetUtcNow();
        public int TimerCount { get { lock (_gate) return _timerCount; } }
        public TimeSpan LastDelay { get { lock (_gate) return _lastDelay; } }
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            lock (_gate)
            {
                var timer = _time.CreateTimer(callback, state, dueTime, period);
                _lastDelay = dueTime;
                _timerCount++;
                return timer;
            }
        }
        public void Advance(TimeSpan elapsed) => _time.Advance(elapsed);
    }
}
