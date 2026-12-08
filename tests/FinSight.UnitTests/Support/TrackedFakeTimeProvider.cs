using Microsoft.Extensions.Time.Testing;

namespace FinSight.UnitTests.Support;

// BackgroundService.ExecuteAsync eşzamansız başlayabilir: test zamanı ilerletmeden önce servisin gecikmesini (zamanlayıcısını)
// gerçekten kurduğundan emin olmalı. Aksi halde Advance boşa gider ve test zamanlamaya bağlı (flaky) olur.
public sealed class TrackedFakeTimeProvider : FakeTimeProvider
{
    private int _timersCreated;

    public TrackedFakeTimeProvider(DateTimeOffset start)
        : base(start)
    {
        SetLocalTimeZone(TimeZoneInfo.Utc);
    }

    public int TimersCreated => Volatile.Read(ref _timersCreated);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        Interlocked.Increment(ref _timersCreated);
        return timer;
    }

    public async Task WaitForTimersAsync(int count)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (TimersCreated < count)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Expected {count} timers, only {TimersCreated} were created");
            }
            await Task.Delay(1);
        }
    }
}
