using Cronos;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FinSight.SharedKernel.Scheduling;

// Spring @Scheduled(cron = "...") karşılığı. Cron 6 alanlıdır (saniye dahil), Spring gibi sunucunun yerel saat dilimiyle çalışır.
// "-" zamanlanmış işi KAPATIR (Scheduled.CRON_DISABLED). Geçersiz cron açılışta hata verir (Spring de bağlamı başlatmaz).
// İş gövdesi ayrı sınıfta durur (test edilebilir); bu sınıf yalnızca "ne zaman" sorusunu yanıtlar. Zaman TimeProvider'dan gelir.
public abstract class CronBackgroundService : BackgroundService
{
    public const string Disabled = "-";

    // Task.Delay üst sınırı ~49 gündür; uzun beklemeler parça parça yapılır (yıllık cron gibi)
    private static readonly TimeSpan MaxSingleDelay = TimeSpan.FromDays(1);

    private readonly CronExpression? _expression;
    private readonly TimeProvider _timeProvider;
    private readonly TimeZoneInfo _zone;
    private readonly ILogger _logger;

    protected CronBackgroundService(string cron, TimeProvider timeProvider, ILogger logger, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(cron);
        _timeProvider = timeProvider;
        _logger = logger;
        _zone = zone ?? timeProvider.LocalTimeZone; // üretimde TimeZoneInfo.Local, testlerde FakeTimeProvider'ın dilimi
        if (cron == Disabled)
        {
            return;
        }
        // Boş/bozuk ifade: Spring "Exactly one of the 'cron'... attributes is required" / geçersiz cron ile açılışı durdurur
        if (cron.Length == 0)
        {
            throw new ArgumentException("Cron expression must not be empty (use \"-\" to disable the job)", nameof(cron));
        }
        _expression = CronExpression.Parse(cron, CronFormat.IncludeSeconds);
    }

    public bool IsEnabled => _expression is not null;

    // Zamanlama tetiklendiğinde çalışır; istisna dışarı sızarsa döngü sürer (aşağıda yakalanır ve loglanır)
    protected abstract Task RunScheduledAsync(CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_expression is null)
        {
            _logger.LogInformation("Scheduled job {Job} is disabled (cron \"-\")", GetType().Name);
            return;
        }

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var next = _expression.GetNextOccurrence(_timeProvider.GetUtcNow(), _zone);
                if (next is null)
                {
                    return;
                }

                // Uyanma anı hedeften önceyse (zamanlayıcı kaba) tekrar bekle; böylece iş erken/iki kez çalışmaz
                var remaining = next.Value - _timeProvider.GetUtcNow();
                while (remaining > TimeSpan.Zero)
                {
                    await Task.Delay(remaining < MaxSingleDelay ? remaining : MaxSingleDelay, _timeProvider, stoppingToken);
                    remaining = next.Value - _timeProvider.GetUtcNow();
                }

                try
                {
                    await RunScheduledAsync(stoppingToken);
                }
                catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    // Spring: "Unexpected error occurred in scheduled task" — hata sonraki zamanlamayı durdurmaz
                    _logger.LogError(e, "Scheduled job {Job} failed", GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Uygulama kapanıyor
        }
    }
}
