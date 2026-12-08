using FinSight.SharedKernel.Scheduling;
using FinSight.UnitTests.Support;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace FinSight.UnitTests.Scheduling;

// Spring @Scheduled(cron) karşılığı: zaman FakeTimeProvider ile ilerletilir, gerçek bekleme yok
public class CronBackgroundServiceTests
{
    private sealed class CountingService(string cron, TrackedFakeTimeProvider clock, CapturingLogger<CountingService> logger)
        : CronBackgroundService(cron, clock, logger, TimeZoneInfo.Utc)
    {
        private int _runs;
        private readonly SemaphoreSlim _signal = new(0);

        public Func<int, Task>? Behavior { get; init; }

        public List<DateTimeOffset> RunTimes { get; } = [];

        public int Runs => Volatile.Read(ref _runs);

        protected override async Task RunScheduledAsync(CancellationToken cancellationToken)
        {
            RunTimes.Add(clock.GetUtcNow());
            var run = Interlocked.Increment(ref _runs);
            try
            {
                if (Behavior is not null)
                {
                    await Behavior(run);
                }
            }
            finally
            {
                _signal.Release();
            }
        }

        // Gerçek zaman yalnız hata durumunda (10 sn zaman aşımı) devreye girer; bekleme sonucu doğrulanır, sessizce yutulmaz
        public async Task WaitForRunAsync()
            => (await _signal.WaitAsync(TimeSpan.FromSeconds(10))).Should().BeTrue("zamanlanmış iş 10 sn içinde çalışmalıydı");
    }

    private static TrackedFakeTimeProvider ClockAt(string utc) => new(DateTimeOffset.Parse(utc));

    [Fact]
    public async Task DashDisablesTheJob_neverRuns()
    {
        var clock = ClockAt("2027-01-01T00:00:00Z");
        var logger = new CapturingLogger<CountingService>();
        var service = new CountingService("-", clock, logger);

        service.IsEnabled.Should().BeFalse();
        await service.StartAsync(CancellationToken.None);
        // Kapalı servis ExecuteAsync'ten hemen döner: "kapalı" satırı yazıldıktan sonra görev tamamlanır (yoklama/uyku yok)
        await service.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10));
        clock.Advance(TimeSpan.FromDays(10));
        await service.StopAsync(CancellationToken.None);

        service.Runs.Should().Be(0);
        clock.TimersCreated.Should().Be(0);
        logger.Entries.Should().ContainSingle().Which.Message.Should().Contain("disabled");
    }

    [Fact]
    public async Task RunsAtEachCronOccurrence_dailyAtThree()
    {
        var clock = ClockAt("2027-01-01T00:00:00Z");
        var service = new CountingService("0 0 3 * * *", clock, new CapturingLogger<CountingService>());

        service.IsEnabled.Should().BeTrue();
        await service.StartAsync(CancellationToken.None);
        await clock.WaitForTimersAsync(1);

        // 02:59 henüz erken: zamanlayıcı tetiklenmez. Gerçek zamanla beklemeye gerek yok; erken çalışma olsaydı aşağıdaki
        // RunTimes doğrulaması (ilk çalışma tam 03:00) yakalar
        clock.Advance(TimeSpan.FromHours(2).Add(TimeSpan.FromMinutes(59)));
        service.Runs.Should().Be(0);

        clock.Advance(TimeSpan.FromMinutes(1));
        await service.WaitForRunAsync();
        service.Runs.Should().Be(1);

        await clock.WaitForTimersAsync(2);
        clock.Advance(TimeSpan.FromDays(1));
        await service.WaitForRunAsync();
        await service.StopAsync(CancellationToken.None);

        service.RunTimes.Should().Equal(DateTimeOffset.Parse("2027-01-01T03:00:00Z"), DateTimeOffset.Parse("2027-01-02T03:00:00Z"));
    }

    [Fact]
    public async Task SecondsFieldIsHonoured_everyTenSeconds()
    {
        var clock = ClockAt("2027-01-01T00:00:00Z");
        var service = new CountingService("*/10 * * * * *", clock, new CapturingLogger<CountingService>());
        await service.StartAsync(CancellationToken.None);
        await clock.WaitForTimersAsync(1);

        clock.Advance(TimeSpan.FromSeconds(10));
        await service.WaitForRunAsync();

        service.RunTimes.Should().ContainSingle().Which.Should().Be(DateTimeOffset.Parse("2027-01-01T00:00:10Z"));
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task FailingRun_isLoggedAndDoesNotStopTheSchedule()
    {
        var clock = ClockAt("2027-01-01T00:00:00Z");
        var logger = new CapturingLogger<CountingService>();
        var service = new CountingService("0 0 3 * * *", clock, logger)
        {
            Behavior = run => run == 1 ? throw new InvalidOperationException("boom") : Task.CompletedTask,
        };
        await service.StartAsync(CancellationToken.None);
        await clock.WaitForTimersAsync(1);

        clock.Advance(TimeSpan.FromHours(3));
        await service.WaitForRunAsync();
        await clock.WaitForTimersAsync(2);
        clock.Advance(TimeSpan.FromDays(1));
        await service.WaitForRunAsync();
        await service.StopAsync(CancellationToken.None);

        service.Runs.Should().Be(2);
        logger.Entries.Should().Contain(e => e.Level == LogLevel.Error && e.Exception!.Message == "boom");
    }

    [Fact]
    public async Task Stop_cancelsTheWaitWithoutRunning()
    {
        var clock = ClockAt("2027-01-01T00:00:00Z");
        var service = new CountingService("0 0 3 * * *", clock, new CapturingLogger<CountingService>());
        await service.StartAsync(CancellationToken.None);
        await clock.WaitForTimersAsync(1);

        var stop = service.StopAsync(CancellationToken.None);

        await stop.WaitAsync(TimeSpan.FromSeconds(5));
        service.Runs.Should().Be(0);
    }

    [Fact]
    public async Task LongWaits_areSplitIntoChunks_yearlyCron()
    {
        var clock = ClockAt("2027-01-01T00:00:00Z");
        var service = new CountingService("0 0 0 1 1 *", clock, new CapturingLogger<CountingService>());
        await service.StartAsync(CancellationToken.None);

        // 365 gün Task.Delay üst sınırını (~49 gün) aşar; gün gün parçalı bekleme sayesinde iş yine zamanında çalışır
        for (var day = 1; day <= 365 && service.Runs == 0; day++)
        {
            await clock.WaitForTimersAsync(day);
            clock.Advance(TimeSpan.FromDays(1));
        }
        await service.WaitForRunAsync();
        await service.StopAsync(CancellationToken.None);

        service.RunTimes.Should().Equal(DateTimeOffset.Parse("2028-01-01T00:00:00Z"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("0 0 3 * *")]       // 5 alan: saniye yok
    [InlineData("not a cron")]
    public void InvalidCron_failsAtConstruction(string cron)
    {
        var act = () => new CountingService(cron, ClockAt("2027-01-01T00:00:00Z"), new CapturingLogger<CountingService>());

        act.Should().Throw<Exception>();
    }
}
