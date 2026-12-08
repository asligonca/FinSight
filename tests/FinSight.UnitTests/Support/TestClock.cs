using Microsoft.Extensions.Time.Testing;

namespace FinSight.UnitTests.Support;

// Tüm birim testlerinde aynı sabit başlangıç anı: zaman davranışı TimeProvider üzerinden, Thread.Sleep yok
public static class TestClock
{
    public static readonly DateTimeOffset Start = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    public static FakeTimeProvider Create(DateTimeOffset? start = null) => new(start ?? Start);
}
